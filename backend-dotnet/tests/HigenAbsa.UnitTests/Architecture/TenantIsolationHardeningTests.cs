using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Events;
using HigenAbsa.Infrastructure.Tenancy;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Endpoints;
using HigenAbsa.Modules.Inference.Endpoints;
using HigenAbsa.Modules.Reporting.Application.Services;
using HigenAbsa.Modules.Reporting.Endpoints;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Domain;
using HigenAbsa.Modules.Security.Endpoints;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;
using HigenAbsa.UnitTests.Modules.Engagement.Fixtures;
using HigenAbsa.UnitTests.Modules.Security.Fixtures;
using HigenAbsa.WebApi.Caching;
using HigenAbsa.WebApi.Middleware;
using Xunit;

namespace HigenAbsa.UnitTests.Architecture;

public sealed class TenantIsolationHardeningTests
{
    private sealed class FixedTenantProvider(Guid tenantId, bool hasExplicit = true, bool isSuperAdmin = false) : ITenantProvider
    {
        public Guid CurrentTenantId => tenantId;
        public bool HasExplicitTenant => hasExplicit;
        public bool IsSuperAdmin => isSuperAdmin;
    }

    private sealed class StubHostEnvironment(string envName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "HigenAbsa.WebApi";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    private sealed class SpyAuditHandler(List<(Guid? AmbientTenant, UserAuditIntegrationEvent Event)> captured)
        : IIntegrationEventHandler<UserAuditIntegrationEvent>
    {
        public Task HandleAsync(UserAuditIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            captured.Add((AmbientTenantContext.CurrentTenantId, integrationEvent));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task DashboardService_SharedMemoryCache_IsolatesKpiAspectsAndKeywordsByTenantId()
    {
        var tenantA = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
        var tenantB = Guid.Parse("bbbbbbbb-2222-2222-2222-222222222222");
        var sharedMemoryCache = new MemoryCache(new MemoryCacheOptions());
        var dbName = $"ReportingCacheIsolation_{Guid.NewGuid():N}";

        var dbOptions = new DbContextOptionsBuilder<ReportingDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using (var seedDb = new ReportingDbContext(dbOptions, new FixedTenantProvider(tenantA)))
        {
            var revA1 = Guid.NewGuid();
            var revA2 = Guid.NewGuid();
            seedDb.ReadReviews.AddRange(
                new ReadReview { Id = revA1, TenantId = tenantA, StoreId = Guid.NewGuid(), Rating = 5, ReviewCreatedAt = DateTimeOffset.UtcNow },
                new ReadReview { Id = revA2, TenantId = tenantA, StoreId = Guid.NewGuid(), Rating = 1, ReviewCreatedAt = DateTimeOffset.UtcNow });
            seedDb.ReadAnalyses.AddRange(
                new ReadReviewAIAnalysis { Id = Guid.NewGuid(), TenantId = tenantA, ReviewId = revA1, OverallSentiment = "POS", ProcessedAt = DateTimeOffset.UtcNow },
                new ReadReviewAIAnalysis { Id = Guid.NewGuid(), TenantId = tenantA, ReviewId = revA2, OverallSentiment = "NEG", ProcessedAt = DateTimeOffset.UtcNow });
            seedDb.ReadAspects.Add(new ReadReviewAspect { Id = 1, TenantId = tenantA, ReviewId = revA2, MacroCategory = "PRODUCT", MicroAspect = "A_ONLY", Sentiment = "NEG" });
            seedDb.ReadKeywords.Add(new ReadReviewKeyword { Id = 1, TenantId = tenantA, ReviewId = revA2, Keyword = "lỗi_alpha", Weight = 1.5f });
            await seedDb.SaveChangesAsync();
        }

        await using (var seedDbB = new ReportingDbContext(dbOptions, new FixedTenantProvider(tenantB)))
        {
            var revB1 = Guid.NewGuid();
            seedDbB.ReadReviews.Add(new ReadReview { Id = revB1, TenantId = tenantB, StoreId = Guid.NewGuid(), Rating = 5, ReviewCreatedAt = DateTimeOffset.UtcNow });
            seedDbB.ReadAnalyses.Add(new ReadReviewAIAnalysis { Id = Guid.NewGuid(), TenantId = tenantB, ReviewId = revB1, OverallSentiment = "POS", ProcessedAt = DateTimeOffset.UtcNow });
            seedDbB.ReadAspects.Add(new ReadReviewAspect { Id = 2, TenantId = tenantB, ReviewId = revB1, MacroCategory = "SHIPPING", MicroAspect = "B_ONLY", Sentiment = "POS" });
            seedDbB.ReadKeywords.Add(new ReadReviewKeyword { Id = 2, TenantId = tenantB, ReviewId = revB1, Keyword = "tốt_beta", Weight = 1.0f });
            await seedDbB.SaveChangesAsync();
        }

        await using var dbA = new ReportingDbContext(dbOptions, new FixedTenantProvider(tenantA));
        await using var dbB = new ReportingDbContext(dbOptions, new FixedTenantProvider(tenantB));
        var svcA = new DashboardService(dbA, sharedMemoryCache);
        var svcB = new DashboardService(dbB, sharedMemoryCache);

        var kpiA = await svcA.GetKpiAsync(null, null);
        var kpiB = await svcB.GetKpiAsync(null, null);
        var aspectsA = await svcA.GetAspectSummaryAsync();
        var aspectsB = await svcB.GetAspectSummaryAsync();
        var kwA = await svcA.GetKeywordAnalyticsAsync();
        var kwB = await svcB.GetKeywordAnalyticsAsync();

        Assert.Equal(2, kpiA.TotalReviews);
        Assert.Equal(1, kpiB.TotalReviews);
        Assert.Single(aspectsA);
        Assert.Equal("A_ONLY", aspectsA[0].MicroAspect);
        Assert.Single(aspectsB);
        Assert.Equal("B_ONLY", aspectsB[0].MicroAspect);
        Assert.Equal("lỗi_alpha", Assert.Single(kwA).Keyword);
        Assert.Equal("tốt_beta", Assert.Single(kwB).Keyword);
    }

    [Fact]
    public async Task TenantAwareOutputCachePolicy_AllowsAuthorizedGetAndVariesByTenantId()
    {
        var policy = new TenantAwareOutputCachePolicy();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var servicesA = new ServiceCollection()
            .AddSingleton<ITenantProvider>(new FixedTenantProvider(tenantA))
            .BuildServiceProvider();
        var httpA = new DefaultHttpContext { RequestServices = servicesA };
        httpA.Request.Method = HttpMethods.Get;
        httpA.Request.Headers.Authorization = "Bearer user-a-jwt";

        var ctxA = new OutputCacheContext { HttpContext = httpA };
        await policy.CacheRequestAsync(ctxA, CancellationToken.None);

        Assert.True(ctxA.EnableOutputCaching);
        Assert.True(ctxA.AllowCacheLookup);
        Assert.True(ctxA.AllowCacheStorage);
        Assert.Equal(tenantA.ToString("N"), ctxA.CacheVaryByRules.VaryByValues["tenant"]);
        Assert.NotEqual(tenantB.ToString("N"), ctxA.CacheVaryByRules.VaryByValues["tenant"]);

        // POST không được cache
        httpA.Request.Method = HttpMethods.Post;
        var ctxPost = new OutputCacheContext { HttpContext = httpA };
        await policy.CacheRequestAsync(ctxPost, CancellationToken.None);
        Assert.False(ctxPost.EnableOutputCaching);
    }

    [Fact]
    public async Task NotificationService_DispatchesToTenantScopedSignalRGroupsOnly()
    {
        var tenantA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
        var tenantB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

        using var scope = AmbientTenantContext.Use(tenantA);
        using var context = new EngagementTestContext();

        // EngagementTestContext dùng DefaultTenantId nếu DbContext không nhận tenantProvider, vì vậy tạo NotificationService với DbContext nhận tenantProviderA
        var options = new DbContextOptionsBuilder<HigenAbsa.Modules.Engagement.Infrastructure.EngagementDbContext>()
            .UseInMemoryDatabase($"NotifTenantIso_{Guid.NewGuid():N}")
            .Options;
        await using var dbA = new HigenAbsa.Modules.Engagement.Infrastructure.EngagementDbContext(options, new FixedTenantProvider(tenantA));
        await using var dbB = new HigenAbsa.Modules.Engagement.Infrastructure.EngagementDbContext(options, new FixedTenantProvider(tenantB));

        var hub = new SpyNotificationHubContext();
        var svcA = new HigenAbsa.Modules.Engagement.Application.Services.NotificationService(dbA, hub);
        var svcB = new HigenAbsa.Modules.Engagement.Application.Services.NotificationService(dbB, hub);

        var userB = Guid.NewGuid();
        await svcA.CreateAndDispatchAsync(null, Guid.NewGuid(), "NEGATIVE_REVIEW", "WARNING", "A", "Msg A");
        await svcB.CreateAndDispatchAsync(userB, Guid.NewGuid(), "TICKET_ASSIGNED", "INFO", "B", "Msg B");

        Assert.Equal(2, hub.SentMessages.Count);
        Assert.Equal(NotificationHub.TenantAllStaffGroup(tenantA), hub.SentMessages[0].Group);
        Assert.Equal(NotificationHub.TenantUserGroup(tenantB, userB), hub.SentMessages[1].Group);
        Assert.NotEqual(NotificationHub.TenantAllStaffGroup(tenantB), hub.SentMessages[0].Group);
    }

    [Fact]
    public async Task AuthService_PrivilegeEscalationToSuperAdmin_BlockedForTenantAdmin_AllowedForSuperAdmin()
    {
        using var context = new SecurityTestContext();

        // Admin thường (không phải SUPER_ADMIN) cố tạo hoặc nâng quyền lên SUPER_ADMIN -> bị chặn
        var adminUser = await context.AuthService.CreateUserAsync(new CreateUserRequest
        {
            Email = "normal-admin@higen.vn",
            Password = "Password@123",
            FullName = "Normal Admin",
            Role = "ADMIN"
        });

        await Assert.ThrowsAsync<TenantAccessDeniedException>(() =>
            context.AuthService.CreateUserAsync(new CreateUserRequest
            {
                Email = "escalate@higen.vn",
                Password = "Password@123",
                FullName = "Escalate",
                Role = "SUPER_ADMIN"
            }));

        await Assert.ThrowsAsync<TenantAccessDeniedException>(() =>
            context.AuthService.UpdateUserAsync(adminUser.Id, new UpdateUserRequest
            {
                Role = "SUPER_ADMIN"
            }));

        // Khi đang ở ngữ cảnh SUPER_ADMIN -> tạo thành công SUPER_ADMIN
        using var superScope = AmbientTenantContext.Use(TenantConstants.DefaultTenantId, isSuperAdmin: true);
        var createdSuper = await context.AuthService.CreateUserAsync(new CreateUserRequest
        {
            Email = "superadmin@higen.vn",
            Password = "Password@123",
            FullName = "Platform Super",
            Role = "SUPER_ADMIN"
        });
        Assert.Equal("SUPER_ADMIN", createdSuper.Role);
    }

    [Fact]
    public void PrivilegedControllers_AuthorizeAttribute_IncludesSuperAdmin()
    {
        var userAuth = Attribute.GetCustomAttribute(typeof(UserController), typeof(AuthorizeAttribute)) as AuthorizeAttribute;
        var auditAuth = Attribute.GetCustomAttribute(typeof(AuditLogController), typeof(AuthorizeAttribute)) as AuthorizeAttribute;
        var exportMethod = typeof(InferenceController).GetMethod(nameof(InferenceController.ExportLabelFeedbackJsonl));
        var exportAuth = exportMethod != null ? Attribute.GetCustomAttribute(exportMethod, typeof(AuthorizeAttribute)) as AuthorizeAttribute : null;

        Assert.NotNull(userAuth);
        Assert.Contains("SUPER_ADMIN", userAuth!.Roles!);
        Assert.Contains("ADMIN", userAuth.Roles!);

        Assert.NotNull(auditAuth);
        Assert.Contains("SUPER_ADMIN", auditAuth!.Roles!);

        Assert.NotNull(exportAuth);
        Assert.Contains("SUPER_ADMIN", exportAuth!.Roles!);
    }

    [Fact]
    public void HttpTenantProvider_XTenantIdHeader_HonoredOnlyForSuperAdmin()
    {
        var claimTenant = Guid.NewGuid();
        var headerTenant = Guid.NewGuid();

        HttpContext BuildContext(string role)
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.Headers[TenantConstants.HeaderName] = headerTenant.ToString();
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, role),
                new Claim(TenantConstants.ClaimType, claimTenant.ToString())
            ], "Bearer"));
            return ctx;
        }

        // ADMIN thường giả mạo X-Tenant-Id -> phải bị bỏ qua, dùng tenant trong JWT claim
        var adminAccessor = new HttpContextAccessor { HttpContext = BuildContext("ADMIN") };
        var adminProvider = new HttpTenantProvider(adminAccessor);
        Assert.Equal(claimTenant, adminProvider.CurrentTenantId);

        // SUPER_ADMIN truyền X-Tenant-Id hợp lệ -> chuyển ngữ cảnh sang headerTenant
        var superAccessor = new HttpContextAccessor { HttpContext = BuildContext("SUPER_ADMIN") };
        var superProvider = new HttpTenantProvider(superAccessor);
        Assert.Equal(headerTenant, superProvider.CurrentTenantId);
    }

    [Fact]
    public async Task ResponseService_And_GlobalExceptionMiddleware_EnforceIdorAndHttp400Or404Mapping()
    {
        using var context = new EngagementTestContext();
        var missingReviewId = Guid.NewGuid();
        var missingStoreId = Guid.NewGuid();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            context.ResponseService.SendManualResponseAsync(missingReviewId, new SendResponseRequest { ResponseText = "Hello" }, Guid.NewGuid()));

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            context.ResponseService.CreateTemplateAsync(new CreateTemplateRequest
            {
                StoreId = missingStoreId,
                Title = "T",
                ContentTemplate = "Hi"
            }, Guid.NewGuid()));

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            context.ResponseService.CreateRuleAsync(new CreateRuleRequest
            {
                StoreId = missingStoreId,
                RuleName = "R"
            }));

        // Kiểm chứng GlobalExceptionMiddleware ánh xạ KeyNotFoundException -> 404, ArgumentException -> 400
        async Task<int> InvokeAndGetStatus(Exception toThrow)
        {
            var http = new DefaultHttpContext();
            http.Response.Body = new MemoryStream();
            var mw = new GlobalExceptionMiddleware(
                _ => throw toThrow,
                NullLogger<GlobalExceptionMiddleware>.Instance,
                new StubHostEnvironment(Environments.Production));
            await mw.InvokeAsync(http);
            return http.Response.StatusCode;
        }

        Assert.Equal(404, await InvokeAndGetStatus(new KeyNotFoundException("Not found")));
        Assert.Equal(400, await InvokeAndGetStatus(new ArgumentException("Bad input")));
        Assert.Equal(403, await InvokeAndGetStatus(new TenantAccessDeniedException("Denied")));
    }

    [Fact]
    public async Task AuthController_LogoutWithoutCookieOrBody_RevokesAllActiveTokensForUser_AndEventBusPropagatesTenant()
    {
        var tenantB = Guid.Parse("bbbbbbbb-9999-9999-9999-999999999999");
        using var context = new SecurityTestContext();

        using (var _ = AmbientTenantContext.Use(tenantB, isSuperAdmin: true))
        {
            await context.AuthService.CreateUserAsync(new CreateUserRequest
            {
                TenantId = tenantB,
                Email = "userb@higen.vn",
                Password = "Password@123",
                FullName = "User B",
                Role = "ADMIN"
            });
        }

        var loginResp = await context.AuthService.LoginAsync(new LoginRequest
        {
            Email = "userb@higen.vn",
            Password = "Password@123"
        }, "10.0.0.1");

        var controller = new AuthController(
            context.AuthService,
            NullLogger<AuthController>.Instance,
            new StubHostEnvironment(Environments.Production));
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, loginResp.User.Id.ToString()),
                new Claim(TenantConstants.ClaimType, tenantB.ToString())
            ], "Bearer"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };

        var result = await controller.Logout(null);
        Assert.IsType<OkObjectResult>(result);

        var tokens = await context.DbContext.RefreshTokens
            .IgnoreQueryFilters()
            .Where(t => t.UserId == loginResp.User.Id)
            .ToListAsync();
        Assert.Single(tokens);
        Assert.True(tokens[0].IsRevoked);

        // Kiểm chứng InMemoryEventBus tự đặt AmbientTenantContext theo evt.TenantId
        var captured = new List<(Guid?, UserAuditIntegrationEvent)>();
        var busServices = new ServiceCollection()
            .AddSingleton(captured)
            .AddTransient<IIntegrationEventHandler<UserAuditIntegrationEvent>, SpyAuditHandler>()
            .BuildServiceProvider();
        var bus = new InMemoryEventBus(busServices.GetRequiredService<IServiceScopeFactory>());

        await bus.PublishAsync(new UserAuditIntegrationEvent(loginResp.User.Id, "LOGIN", "SystemUser", null, null, null)
        {
            TenantId = tenantB
        });

        Assert.Single(captured);
        Assert.Equal(tenantB, captured[0].Item1);
    }
}

