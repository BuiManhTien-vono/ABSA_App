using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Tenancy;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.Modules.Inference.Application.Handlers;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.Modules.Reporting.Domain;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Application.Services;
using HigenAbsa.Modules.Security.Domain;
using HigenAbsa.Modules.Security.Endpoints;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;
using HigenAbsa.UnitTests.Modules.Inference.Fixtures;

namespace HigenAbsa.UnitTests.Architecture;

public class MultiTenancyIsolationTests
{
    private static DbContextOptions<T> BuildInMemoryOptions<T>(
        string dbName,
        TenantSaveChangesInterceptor interceptor) where T : DbContext
        => new DbContextOptionsBuilder<T>()
            .UseInMemoryDatabase(dbName)
            .AddInterceptors(interceptor)
            .Options;

    [Fact]
    public async Task FiveSchemas_CrossTenantIsolation_BlocksReadAndThrowsIdorOnCrossTenantWrite()
    {
        // [P3-SAAS-01] Kiểm thử cô lập dữ liệu chéo trên cả 5 Schema: Tenant B biết chính xác Guid của Tenant A vẫn không đọc/sửa được (0% rò rỉ)
        var provider = new HttpTenantProvider();
        var interceptor = new TenantSaveChangesInterceptor(provider);

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var suffix = Guid.NewGuid().ToString("N");
        var secDbName = $"Sec_{suffix}";
        var coreDbName = $"Core_{suffix}";
        var infDbName = $"Inf_{suffix}";
        var engDbName = $"Eng_{suffix}";
        var rptDbName = $"Rpt_{suffix}";

        var userAId = Guid.NewGuid();
        var storeAId = Guid.NewGuid();
        var reviewAId = Guid.NewGuid();
        var analysisAId = Guid.NewGuid();
        var ticketAId = Guid.NewGuid();
        var notifAId = Guid.NewGuid();
        var auditAId = Guid.NewGuid();

        // 1. Arrange: Tenant A tạo dữ liệu trên cả 5 DbContext (Interceptor tự gán TenantId = tenantA)
        using (AmbientTenantContext.Use(tenantA))
        {
            await using var secA = new SecurityDbContext(BuildInMemoryOptions<SecurityDbContext>(secDbName, interceptor), provider);
            secA.SystemUsers.Add(new SystemUser { Id = userAId, Email = "a@tenant-a.vn", PasswordHash = "hash", FullName = "User A" });
            await secA.SaveChangesAsync();

            await using var coreA = new CoreSyncDbContext(BuildInMemoryOptions<CoreSyncDbContext>(coreDbName, interceptor), provider);
            coreA.StoreConnections.Add(new StoreConnection { Id = storeAId, PlatformId = 1, StoreName = "Store Tenant A", StoreCodeOnPlatform = "SA" });
            coreA.Reviews.Add(new Review { Id = reviewAId, StoreId = storeAId, PlatformReviewId = "REV-A-1", Rating = 1, CommentText = "Lỗi từ Tenant A" });
            await coreA.SaveChangesAsync();

            await using var infA = new InferenceDbContext(BuildInMemoryOptions<InferenceDbContext>(infDbName, interceptor), provider);
            infA.ReviewAIAnalyses.Add(new ReviewAIAnalysis { Id = analysisAId, ReviewId = reviewAId, OverallSentiment = "NEG", SentimentScore = 0.95f });
            infA.ReviewKeywords.Add(new ReviewKeyword { ReviewId = reviewAId, Keyword = "lỗi tenant a", Weight = 1.4f });
            await infA.SaveChangesAsync();

            await using var engA = new EngagementDbContext(BuildInMemoryOptions<EngagementDbContext>(engDbName, interceptor), provider);
            engA.Tickets.Add(new Ticket { Id = ticketAId, ReviewId = reviewAId, StoreId = storeAId, Title = "Ticket A" });
            engA.Notifications.Add(new Notification { Id = notifAId, StoreId = storeAId, Type = "NEGATIVE_REVIEW", Title = "Alert A", Message = "Msg A" });
            await engA.SaveChangesAsync();

            await using var rptA = new ReportingDbContext(BuildInMemoryOptions<ReportingDbContext>(rptDbName, interceptor), provider);
            rptA.AuditLogs.Add(new AuditLog { Id = auditAId, Action = "LOGIN", EntityName = "SystemUser", EntityId = userAId.ToString() });
            await rptA.SaveChangesAsync();
        }

        // 2. Act & Assert: Tenant B truy vấn đích danh Guid của Tenant A -> 0 bản ghi trả về trên cả 5 Schema
        using (AmbientTenantContext.Use(tenantB))
        {
            await using var secB = new SecurityDbContext(BuildInMemoryOptions<SecurityDbContext>(secDbName, interceptor), provider);
            await using var coreB = new CoreSyncDbContext(BuildInMemoryOptions<CoreSyncDbContext>(coreDbName, interceptor), provider);
            await using var infB = new InferenceDbContext(BuildInMemoryOptions<InferenceDbContext>(infDbName, interceptor), provider);
            await using var engB = new EngagementDbContext(BuildInMemoryOptions<EngagementDbContext>(engDbName, interceptor), provider);
            await using var rptB = new ReportingDbContext(BuildInMemoryOptions<ReportingDbContext>(rptDbName, interceptor), provider);

            Assert.Null(await secB.SystemUsers.FirstOrDefaultAsync(u => u.Id == userAId));
            Assert.Null(await coreB.StoreConnections.FirstOrDefaultAsync(s => s.Id == storeAId));
            Assert.Null(await coreB.Reviews.FirstOrDefaultAsync(r => r.Id == reviewAId));
            Assert.Null(await infB.ReviewAIAnalyses.FirstOrDefaultAsync(a => a.ReviewId == reviewAId));
            Assert.Empty(await infB.ReviewKeywords.Where(k => k.ReviewId == reviewAId).ToListAsync());
            Assert.Null(await engB.Tickets.FirstOrDefaultAsync(t => t.Id == ticketAId));
            Assert.Null(await engB.Notifications.FirstOrDefaultAsync(n => n.Id == notifAId));
            Assert.Null(await rptB.AuditLogs.FirstOrDefaultAsync(a => a.Id == auditAId));

            // Kiểm chứng IDOR interceptor: cố tình tạo hoặc sửa entity gắn TenantId = tenantA khi đang là Tenant B -> ném TenantAccessDeniedException (403)
            var maliciousTicket = new Ticket { Id = Guid.NewGuid(), TenantId = tenantA, ReviewId = reviewAId, StoreId = storeAId, Title = "IDOR Write" };
            engB.Tickets.Add(maliciousTicket);
            await Assert.ThrowsAsync<TenantAccessDeniedException>(() => engB.SaveChangesAsync());
            engB.Entry(maliciousTicket).State = EntityState.Detached;

            // Dữ liệu mới do Tenant B tạo tự động được gắn TenantId = tenantB
            var storeB = new StoreConnection { Id = Guid.NewGuid(), PlatformId = 1, StoreName = "Store Tenant B", StoreCodeOnPlatform = "SB" };
            coreB.StoreConnections.Add(storeB);
            await coreB.SaveChangesAsync();
            Assert.Equal(tenantB, storeB.TenantId);
        }
    }

    [Fact]
    public async Task SuperAdmin_CreateTenantAndQuotaEnforcement_BlocksAnalysisWhenMonthlyQuotaExceeded()
    {
        // [P3-SAAS-01] SUPER_ADMIN tạo mới Tenant với QuotaPerMonth = 2 -> đánh giá thứ 3 bị từ chối bởi ITenantQuotaContract
        var controllerAuth = Attribute.GetCustomAttribute(typeof(TenantController), typeof(AuthorizeAttribute)) as AuthorizeAttribute;
        Assert.NotNull(controllerAuth);
        Assert.Equal("SUPER_ADMIN", controllerAuth!.Roles);

        var provider = new HttpTenantProvider();
        var interceptor = new TenantSaveChangesInterceptor(provider);
        var suffix = Guid.NewGuid().ToString("N");

        await using var secDb = new SecurityDbContext(BuildInMemoryOptions<SecurityDbContext>($"SecQuota_{suffix}", interceptor), provider);
        var tenantController = new TenantController(secDb);

        var createAction = await tenantController.CreateTenant(new CreateTenantRequest
        {
            Name = "Công ty TNHH SaaS Test",
            PlanTier = "PRO",
            QuotaPerMonth = 2
        });
        var createdResult = Assert.IsType<CreatedResult>(createAction);
        var tenantDto = Assert.IsType<TenantDto>(createdResult.Value);
        Assert.Equal(2, tenantDto.QuotaPerMonth);

        var quotaService = new TenantQuotaService(secDb);
        await using var infDb = new InferenceDbContext(BuildInMemoryOptions<InferenceDbContext>($"InfQuota_{suffix}", interceptor), provider);
        var handler = new ReviewCreatedEventHandler(infDb, new FakeInferenceService(), new SpyEventBus(), quotaService);

        using (AmbientTenantContext.Use(tenantDto.Id))
        {
            await handler.HandleAsync(new ReviewCreatedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), 5, "Tốt 1", DateTimeOffset.UtcNow));
            await handler.HandleAsync(new ReviewCreatedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), 5, "Tốt 2", DateTimeOffset.UtcNow));

            var rev3 = Guid.NewGuid();
            await handler.HandleAsync(new ReviewCreatedIntegrationEvent(rev3, Guid.NewGuid(), 5, "Tốt 3 vượt hạn mức", DateTimeOffset.UtcNow));

            // Đánh giá thứ 3 bị chặn vì vượt QuotaPerMonth = 2
            Assert.Equal(2, await infDb.ReviewAIAnalyses.CountAsync());
            Assert.Null(await infDb.ReviewAIAnalyses.FirstOrDefaultAsync(a => a.ReviewId == rev3));
        }
    }
}

