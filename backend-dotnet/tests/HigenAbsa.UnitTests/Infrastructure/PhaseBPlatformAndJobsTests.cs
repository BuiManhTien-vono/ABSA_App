using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Auditing;
using HigenAbsa.Infrastructure.Security;
using HigenAbsa.Modules.CoreSync.Application.Services;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.Modules.Reporting.Domain;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Application.Services;
using HigenAbsa.Modules.Security.Domain;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Auditing;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Security;
using HigenAbsa.SharedKernel.Tenancy;
using HigenAbsa.UnitTests.Modules.CoreSync.Fixtures;
using HigenAbsa.UnitTests.Modules.Engagement.Fixtures;
using HigenAbsa.UnitTests.Modules.Inference.Fixtures;
using HigenAbsa.UnitTests.Modules.Security.Fixtures;

namespace HigenAbsa.UnitTests.Infrastructure;

public class PhaseBPlatformAndJobsTests
{
    private sealed class StubCurrentUserAccessor(Guid? userId, string? ipAddress) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
        public string? IpAddress { get; } = ipAddress;
    }

    private sealed class SpyAuditTrailSink : IAuditTrailSink
    {
        public List<AuditTrailEntry> Entries { get; } = [];

        public Task WriteAsync(IReadOnlyList<AuditTrailEntry> entries, CancellationToken cancellationToken = default)
        {
            Entries.AddRange(entries);
            return Task.CompletedTask;
        }
    }

    private sealed class StubReviewIngestionContract : IReviewIngestionContract
    {
        public List<IngestedReviewResult> Ingested { get; } = [];

        public Task<IngestedReviewResult> IngestAsync(IngestReviewRequest request, CancellationToken cancellationToken = default)
        {
            var result = new IngestedReviewResult(
                Guid.NewGuid(),
                request.StoreId ?? Guid.Parse("eeeeeeee-0000-0000-0000-000000000001"),
                request.StoreName ?? "Excel Import Store",
                request.CustomerName,
                request.ProductName);
            Ingested.Add(result);
            return Task.FromResult(result);
        }
    }

    [Fact]
    public async Task AuditableInterceptor_CapturesAddedAndModifiedEntities_AndRedactsSecrets()
    {
        var actorId = Guid.NewGuid();
        var sink = new SpyAuditTrailSink();
        var interceptor = new AuditableSaveChangesInterceptor(
            new StubCurrentUserAccessor(actorId, "10.0.0.5"),
            sink,
            NullLogger<AuditableSaveChangesInterceptor>.Instance);

        var options = new DbContextOptionsBuilder<SecurityDbContext>()
            .UseInMemoryDatabase($"AuditSecDb_{Guid.NewGuid()}")
            .AddInterceptors(interceptor)
            .Options;

        await using var db = new SecurityDbContext(options);
        var user = new SystemUser
        {
            Id = Guid.NewGuid(),
            TenantId = TenantConstants.DefaultTenantId,
            Email = "audit.target@higen.vn",
            PasswordHash = "secret_hash_v1",
            FullName = "Initial Name",
            Role = "CSKH_STAFF",
        };
        db.SystemUsers.Add(user);
        await db.SaveChangesAsync();

        Assert.Single(sink.Entries);
        var added = sink.Entries[0];
        Assert.Equal("ADDED", added.Action);
        Assert.Equal("SystemUser", added.EntityName);
        Assert.Equal(actorId, added.UserId);
        Assert.Contains(AuditableSaveChangesInterceptor.Redacted, added.NewValuesJson);
        Assert.DoesNotContain("secret_hash_v1", added.NewValuesJson);

        user.FullName = "Updated Name";
        user.PasswordHash = "secret_hash_v2";
        await db.SaveChangesAsync();

        Assert.Equal(2, sink.Entries.Count);
        var modified = sink.Entries[1];
        Assert.Equal("MODIFIED", modified.Action);
        Assert.Contains("Initial Name", modified.OldValuesJson);
        Assert.Contains("Updated Name", modified.NewValuesJson);
        Assert.DoesNotContain("secret_hash_v2", modified.NewValuesJson);
        Assert.Contains(AuditableSaveChangesInterceptor.Redacted, modified.NewValuesJson);
    }

    [Fact]
    public async Task AuditableInterceptor_IgnoresUnauditedEntities_AndPreventsAuditLogRecursion()
    {
        var sink = new SpyAuditTrailSink();
        var interceptor = new AuditableSaveChangesInterceptor(
            new StubCurrentUserAccessor(Guid.NewGuid(), "127.0.0.1"),
            sink,
            NullLogger<AuditableSaveChangesInterceptor>.Instance);

        var options = new DbContextOptionsBuilder<ReportingDbContext>()
            .UseInMemoryDatabase($"AuditRepDb_{Guid.NewGuid()}")
            .AddInterceptors(interceptor)
            .Options;

        await using var db = new ReportingDbContext(options);
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            TenantId = TenantConstants.DefaultTenantId,
            Action = "LOGIN",
            EntityName = "SystemUser",
            EntityId = Guid.NewGuid().ToString(),
        });
        await db.SaveChangesAsync();

        Assert.Empty(sink.Entries);
    }

    [Fact]
    public async Task ProductService_GetProductReviewsAsync_BatchesInferenceLookupWithoutNPlusOne()
    {
        using var ctx = new CoreSyncTestContext();
        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        ctx.DbContext.StoreConnections.Add(new StoreConnection
        {
            Id = storeId,
            TenantId = TenantConstants.DefaultTenantId,
            PlatformId = 1,
            StoreName = "Shopee Flagship",
            StoreCodeOnPlatform = "SHP_BATCH_1",
        });
        ctx.DbContext.Products.Add(new Product
        {
            Id = productId,
            TenantId = TenantConstants.DefaultTenantId,
            StoreId = storeId,
            PlatformProductId = "P_100",
            Name = "Loa Bluetooth Mini",
        });

        for (int i = 0; i < 5; i++)
        {
            var reviewId = Guid.NewGuid();
            var isNeg = i < 3;
            ctx.DbContext.Reviews.Add(new Review
            {
                Id = reviewId,
                TenantId = TenantConstants.DefaultTenantId,
                StoreId = storeId,
                ProductId = productId,
                PlatformReviewId = $"REV_{i}",
                Rating = isNeg ? (byte)1 : (byte)5,
                CommentText = isNeg ? "Rè và pin yếu" : "Âm thanh rất hay",
                ReviewCreatedAt = DateTimeOffset.UtcNow.AddMinutes(-i),
            });
            ctx.FakeInferenceLookup.Analyses[reviewId] = new InferenceSummaryContractDto(
                reviewId, isNeg ? "NEG" : "POS", 0.94f, null, null);
        }
        await ctx.DbContext.SaveChangesAsync();

        var paged = await ctx.ProductService.GetProductReviewsAsync(productId, 1, 20, null, "NEG");

        Assert.Equal(3, paged.TotalCount);
        Assert.Equal(3, paged.Items.Count);
        Assert.Equal(0, ctx.FakeInferenceLookup.GetAnalysisByReviewIdCalls);
        Assert.Equal(1, ctx.FakeInferenceLookup.GetAnalysesByReviewIdsCalls);
        Assert.Equal(1, ctx.FakeInferenceLookup.GetReviewIdsBySentimentCalls);
    }

    [Fact]
    public async Task DelayedReplyDispatchJob_DispatchesDueQueuedResponses_AndMarksReviewReplied()
    {
        var dbName = $"DelayedReplyDb_{Guid.NewGuid()}";
        var fakeReviewLookup = new FakeReviewLookup();

        var services = new ServiceCollection();
        services.AddDbContext<EngagementDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton<IReviewLookupContract>(fakeReviewLookup);
        await using var sp = services.BuildServiceProvider();

        var dueReviewId = Guid.NewGuid();
        var dueRespId = Guid.NewGuid();
        var futureRespId = Guid.NewGuid();

        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<EngagementDbContext>();
            db.ReviewResponses.AddRange(
                new ReviewResponse
                {
                    Id = dueRespId,
                    TenantId = TenantConstants.DefaultTenantId,
                    ReviewId = dueReviewId,
                    ResponseText = "Cảm ơn bạn đã ủng hộ!",
                    Status = "QUEUED",
                    SentAt = DateTimeOffset.UtcNow.AddMinutes(-2),
                },
                new ReviewResponse
                {
                    Id = futureRespId,
                    TenantId = TenantConstants.DefaultTenantId,
                    ReviewId = Guid.NewGuid(),
                    ResponseText = "Phản hồi hẹn giờ tương lai",
                    Status = "QUEUED",
                    SentAt = DateTimeOffset.UtcNow.AddHours(1),
                });
            await db.SaveChangesAsync();
        }

        var job = new DelayedReplyDispatchJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DelayedReplyDispatchWorker>.Instance);

        var count = await job.RunAsync();

        Assert.Equal(1, count);
        Assert.Single(fakeReviewLookup.RepliedReviewIds);
        Assert.Equal(dueReviewId, fakeReviewLookup.RepliedReviewIds[0]);

        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<EngagementDbContext>();
        var due = await verifyDb.ReviewResponses.IgnoreQueryFilters().FirstAsync(r => r.Id == dueRespId);
        var future = await verifyDb.ReviewResponses.IgnoreQueryFilters().FirstAsync(r => r.Id == futureRespId);
        Assert.Equal("SENT", due.Status);
        Assert.Equal("QUEUED", future.Status);
    }

    [Fact]
    public async Task ScheduledStoreSyncJob_UpdatesLastSyncedAtForConnectedStoresWithAccessToken()
    {
        var dbName = $"StoreSyncDb_{Guid.NewGuid()}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddDbContext<CoreSyncDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IMarketplaceConnector, ShopeeMarketplaceConnector>();
        services.AddScoped<IMarketplaceConnectorResolver, MarketplaceConnectorResolver>();
        await using var sp = services.BuildServiceProvider();

        var connectedId = Guid.NewGuid();
        var disconnectedId = Guid.NewGuid();

        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
            db.Database.EnsureCreated();
            db.StoreConnections.AddRange(
                new StoreConnection
                {
                    Id = connectedId,
                    TenantId = TenantConstants.DefaultTenantId,
                    PlatformId = 1, // SHOPEE
                    StoreName = "Shopee Synced Store",
                    StoreCodeOnPlatform = "SHP_SYNC_1",
                    AccessToken = "sandbox_tok_123",
                    Status = "CONNECTED",
                    LastSyncedAt = null,
                },
                new StoreConnection
                {
                    Id = disconnectedId,
                    TenantId = TenantConstants.DefaultTenantId,
                    PlatformId = 2,
                    StoreName = "Shopee Offline",
                    StoreCodeOnPlatform = "SHP_SYNC_2",
                    AccessToken = "sandbox_tok_456",
                    Status = "DISCONNECTED",
                    LastSyncedAt = null,
                });
            await db.SaveChangesAsync();
        }

        var job = new ScheduledStoreSyncJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ScheduledStoreSyncJob>.Instance);

        var synced = await job.RunAsync();

        Assert.Equal(1, synced);
        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
        var connected = await verifyDb.StoreConnections.IgnoreQueryFilters().FirstAsync(s => s.Id == connectedId);
        var disconnected = await verifyDb.StoreConnections.IgnoreQueryFilters().FirstAsync(s => s.Id == disconnectedId);
        Assert.NotNull(connected.LastSyncedAt);
        Assert.Null(disconnected.LastSyncedAt);
    }

    [Fact]
    public async Task OAuthTokenRefreshJob_DecryptsRefreshesAndReEncryptsExpiringStoreTokens()
    {
        var dbName = $"OAuthRefreshDb_{Guid.NewGuid()}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var dp = new EphemeralDataProtectionProvider();
        var protector = new DataProtectionSecretProtector(dp, NullLogger<DataProtectionSecretProtector>.Instance);

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<ISecretProtector>(protector);
        services.AddDbContext<CoreSyncDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IMarketplaceConnector, ShopeeMarketplaceConnector>();
        services.AddScoped<IMarketplaceConnectorResolver, MarketplaceConnectorResolver>();
        await using var sp = services.BuildServiceProvider();

        var storeId = Guid.NewGuid();
        var oldEncryptedRefresh = protector.Protect("sandbox_old_refresh_token");

        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
            db.Database.EnsureCreated();
            db.StoreConnections.Add(new StoreConnection
            {
                Id = storeId,
                TenantId = TenantConstants.DefaultTenantId,
                PlatformId = 1, // SHOPEE
                StoreName = "Expiring Shopee Store",
                StoreCodeOnPlatform = "SHP_EXP_1",
                AccessToken = protector.Protect("old_access"),
                RefreshToken = oldEncryptedRefresh,
                TokenExpiresAt = DateTimeOffset.UtcNow.AddHours(2),
                Status = "CONNECTED",
            });
            await db.SaveChangesAsync();
        }

        var job = new OAuthTokenRefreshJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<OAuthTokenRefreshJob>.Instance);

        var refreshed = await job.RunAsync();

        Assert.Equal(1, refreshed);
        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
        var store = await verifyDb.StoreConnections.IgnoreQueryFilters().FirstAsync(s => s.Id == storeId);
        Assert.StartsWith("enc:v1:", store.AccessToken);
        Assert.StartsWith("enc:v1:", store.RefreshToken);
        Assert.NotEqual(oldEncryptedRefresh, store.RefreshToken);
        Assert.True(store.TokenExpiresAt > DateTimeOffset.UtcNow.AddDays(1));
    }

    [Fact]
    public async Task ExpiredRefreshTokenCleanupJob_RemovesTokensExpiredOver30Days_PreservesRecentExpired()
    {
        var dbName = $"RefreshCleanupDb_{Guid.NewGuid()}";
        var services = new ServiceCollection();
        services.AddDbContext<SecurityDbContext>(o => o.UseInMemoryDatabase(dbName));
        await using var sp = services.BuildServiceProvider();

        var oldExpiredId = Guid.NewGuid();
        var recentExpiredId = Guid.NewGuid();
        var activeId = Guid.NewGuid();

        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<SecurityDbContext>();
            db.RefreshTokens.AddRange(
                new RefreshToken
                {
                    Id = oldExpiredId,
                    UserId = Guid.NewGuid(),
                    TenantId = TenantConstants.DefaultTenantId,
                    Token = "tok-old-45d",
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(-45),
                },
                new RefreshToken
                {
                    Id = recentExpiredId,
                    UserId = Guid.NewGuid(),
                    TenantId = TenantConstants.DefaultTenantId,
                    Token = "tok-recent-5d",
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(-5),
                },
                new RefreshToken
                {
                    Id = activeId,
                    UserId = Guid.NewGuid(),
                    TenantId = TenantConstants.DefaultTenantId,
                    Token = "tok-active",
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
                });
            await db.SaveChangesAsync();
        }

        var job = new ExpiredRefreshTokenCleanupJob(sp.GetRequiredService<IServiceScopeFactory>());
        var removed = await job.RunAsync();

        Assert.Equal(1, removed);
        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<SecurityDbContext>();
        var remainingIds = await verifyDb.RefreshTokens.IgnoreQueryFilters().Select(t => t.Id).ToListAsync();
        Assert.DoesNotContain(oldExpiredId, remainingIds);
        Assert.Contains(recentExpiredId, remainingIds);
        Assert.Contains(activeId, remainingIds);
    }

    [Fact]
    public async Task ExcelAnalysisService_EnqueueAndPollBatchJob_TransitionsFromProcessingToCompleted()
    {
        using var ctx = new InferenceTestContext();
        var ingestion = new StubReviewIngestionContract();
        var svc = new ExcelAnalysisService(
            ctx.FakeInferenceService,
            ctx.DbContext,
            ctx.EventBus,
            NullLogger<ExcelAnalysisService>.Instance,
            ingestion);

        const string csv = "product_id,title,content,rating\n101,Tai nghe,Pin khỏe âm hay,5\n102,Tai nghe,Hàng lỗi móp nắp,1\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        var initialStatus = await svc.EnqueueExcelStreamAsync(stream, "batch_sample.csv");

        Assert.Equal("PROCESSING", initialStatus.Status);
        Assert.Equal(2, initialStatus.TotalRows);
        Assert.Equal(0, initialStatus.ProcessedRows);
        Assert.Equal(2, ctx.EventBus.PublishedEvents.OfType<ReviewCreatedIntegrationEvent>().Count());

        ctx.DbContext.ReviewAIAnalyses.AddRange(
            new ReviewAIAnalysis
            {
                Id = Guid.NewGuid(),
                ReviewId = ingestion.Ingested[0].ReviewId,
                OverallSentiment = "POS",
                SentimentScore = 0.95f,
            },
            new ReviewAIAnalysis
            {
                Id = Guid.NewGuid(),
                ReviewId = ingestion.Ingested[1].ReviewId,
                OverallSentiment = "NEG",
                SentimentScore = 0.92f,
            });
        await ctx.DbContext.SaveChangesAsync();

        var completed = await svc.GetBatchJobStatusAsync(initialStatus.BatchId);

        Assert.NotNull(completed);
        Assert.Equal("COMPLETED", completed!.Status);
        Assert.Equal(2, completed.ProcessedRows);
        Assert.Equal(1, completed.PositiveCount);
        Assert.Equal(1, completed.NegativeCount);
    }

    [Fact]
    public void ShopeeMarketplaceConnector_VerifiesValidHmacSha256AndRejectsTamperedPayload()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Marketplace:SHOPEE:AppSecret"] = "shopee-webhook-secret-2026"
            })
            .Build();

        var dbOptions = new DbContextOptionsBuilder<CoreSyncDbContext>()
            .UseInMemoryDatabase($"ShopeeHmacDb_{Guid.NewGuid()}")
            .Options;
        using var db = new CoreSyncDbContext(dbOptions);
        var connector = new ShopeeMarketplaceConnector(db, config);

        const string payload = "{\"event\":\"review.created\",\"shop_id\":123456,\"rating\":1}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("shopee-webhook-secret-2026"));
        var validHex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

        Assert.True(connector.VerifyWebhookSignature(payload, $"sha256={validHex}"));
        Assert.True(connector.VerifyWebhookSignature(payload, validHex));
        Assert.False(connector.VerifyWebhookSignature(payload + "tampered", $"sha256={validHex}"));
        Assert.False(connector.VerifyWebhookSignature(payload, null));
        Assert.False(connector.VerifyWebhookSignature(payload, ""));
    }

    [Fact]
    public async Task TenantSettings_TicketComments_AndActiveSessions_WorkEndToEndInMemory()
    {
        // 1. REQ-SYS-03: TenantSettings encrypts TelegramBotToken with DataProtectionSecretProtector
        using var secCtx = new SecurityTestContext();
        var dp = new EphemeralDataProtectionProvider();
        var protector = new DataProtectionSecretProtector(dp, NullLogger<DataProtectionSecretProtector>.Instance);
        var tenantSettings = new TenantSettingsService(secCtx.DbContext, protector);

        var updatedSettings = await tenantSettings.UpsertForTenantAsync(
            TenantConstants.DefaultTenantId,
            new UpdateTenantSettingsRequest
            {
                NegativeSpikeThreshold = 5,
                NegativeSpikeWindowMinutes = 30,
                TelegramBotToken = "bot999:SECRET_TOKEN_XYZ",
                TelegramChatId = "-10012345",
            });

        Assert.True(updatedSettings.HasTelegramBotToken);
        Assert.Equal(5, updatedSettings.NegativeSpikeThreshold);
        var storedRow = await secCtx.DbContext.TenantSettings.FirstAsync();
        Assert.StartsWith("enc:v1:", storedRow.TelegramBotTokenEncrypted);
        var alertingCfg = await tenantSettings.GetAlertingConfigAsync(TenantConstants.DefaultTenantId);
        Assert.Equal("bot999:SECRET_TOKEN_XYZ", alertingCfg?.TelegramBotToken);

        // 2. REQ-SYS-05: ActiveSessions list & revoke via AuthService
        var reg = await secCtx.AuthService.RegisterAsync(new RegisterRequest
        {
            Email = "sessions.test@higen.vn",
            Password = "Password123!",
            FullName = "Session User",
        }, "127.0.0.1");
        var sessions = await secCtx.AuthService.GetActiveSessionsAsync(reg.User.Id, reg.RefreshToken);
        Assert.Single(sessions);
        Assert.True(sessions[0].IsCurrent);
        var revoked = await secCtx.AuthService.RevokeSessionAsync(reg.User.Id, sessions[0].Id, "127.0.0.1");
        Assert.True(revoked);
        Assert.Empty(await secCtx.AuthService.GetActiveSessionsAsync(reg.User.Id));

        // 3. REQ-SYS-05: Ticket Round-Robin & Internal Comment Thread
        using var engCtx = new EngagementTestContext();
        var staffA = new UserContractDto(Guid.NewGuid(), "CSKH A", "cskh.a@higen.vn", "CSKH_STAFF", true);
        engCtx.UserLookup.Users[staffA.UserId] = staffA;
        var reviewId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        engCtx.StoreLookup.Stores[storeId] = new StoreContractDto(storeId, "Shopee Official", 2, "SHOPEE", "CONNECTED");
        engCtx.ReviewLookup.Reviews[reviewId] = new ReviewContractDto(
            reviewId, storeId, 1, "Hàng giao bị lỗi", DateTimeOffset.UtcNow, "PENDING", "Khách Bảo", "Tai nghe TWS", "Shopee Official");

        var ticket = await engCtx.TicketService.CreateTicketAsync(new CreateTicketRequest
        {
            ReviewId = reviewId,
            Title = "Xử lý đơn lỗi 1 sao",
        });
        Assert.Equal(staffA.UserId, ticket.AssignedToUserId);

        var addedComment = await engCtx.TicketService.AddCommentAsync(
            ticket.Id, staffA.UserId, new CreateTicketCommentRequest { Content = "Đã liên hệ khách đổi sản phẩm", IsInternal = true });
        Assert.NotNull(addedComment);

        var thread = await engCtx.TicketService.GetCommentsAsync(ticket.Id);
        Assert.Single(thread);
        Assert.Equal("Đã liên hệ khách đổi sản phẩm", thread[0].Content);
        Assert.True(thread[0].IsInternal);
    }

    [Fact]
    public void ModelBundle_MergeSingleRowOutputs_PreservesBatchOrderAndClassDimensions()
    {
        var row0 = new Dictionary<string, float[][]>
        {
            ["macro"] = [[0.1f, 0.9f]],
            ["micro"] = [[0.8f, 0.2f, 0.3f]],
            ["micro_sentiment"] = [[0.7f, 0.1f]],
            ["overall"] = [[0.95f, 0.03f, 0.02f]],
        };
        var row1 = new Dictionary<string, float[][]>
        {
            ["macro"] = [[0.6f, 0.4f]],
            ["micro"] = [[0.2f, 0.9f, 0.5f]],
            ["micro_sentiment"] = [[0.2f, 0.85f]],
            ["overall"] = [[0.05f, 0.15f, 0.80f]],
        };

        var merged = ModelBundle.MergeSingleRowOutputs([row0, row1]);

        Assert.Equal(4, merged.Count);
        Assert.Equal(2, merged["macro"].Length);
        Assert.Equal([0.1f, 0.9f], merged["macro"][0]);
        Assert.Equal([0.6f, 0.4f], merged["macro"][1]);
        Assert.Equal([0.05f, 0.15f, 0.80f], merged["overall"][1]);
    }
}
