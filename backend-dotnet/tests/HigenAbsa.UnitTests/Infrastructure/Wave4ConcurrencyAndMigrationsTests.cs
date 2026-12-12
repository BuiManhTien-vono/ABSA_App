using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Messaging;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Handlers;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.UnitTests.Modules.Engagement.Fixtures;

namespace HigenAbsa.UnitTests.Infrastructure;

public sealed class Wave4ConcurrencyAndMigrationsTests
{
    private const string DummySqlConn = "Server=localhost;Database=ParityCheckDb;TrustServerCertificate=True;";

    [Fact]
    public void AllSixDbContexts_HaveMigrationsAndZeroPendingModelChanges()
    {
        // Note: We assert HasPendingModelChanges() directly on each DbContext without ignoring PendingModelChangesWarning
        static void AssertContextParity<TContext>(TContext ctx) where TContext : DbContext
        {
            using (ctx)
            {
                var migrations = ctx.Database.GetMigrations().ToList();
                Assert.NotEmpty(migrations);
                Assert.False(
                    ctx.Database.HasPendingModelChanges(),
                    $"{typeof(TContext).Name} has pending EF Core model changes not captured in migrations.");
            }
        }

        AssertContextParity(new SecurityDbContext(
            new DbContextOptionsBuilder<SecurityDbContext>()
                .UseSqlServer(DummySqlConn, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", SecurityDbContext.SchemaName))
                .Options));

        AssertContextParity(new CoreSyncDbContext(
            new DbContextOptionsBuilder<CoreSyncDbContext>()
                .UseSqlServer(DummySqlConn, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", CoreSyncDbContext.SchemaName))
                .Options));

        AssertContextParity(new InferenceDbContext(
            new DbContextOptionsBuilder<InferenceDbContext>()
                .UseSqlServer(DummySqlConn, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", InferenceDbContext.SchemaName))
                .Options));

        AssertContextParity(new EngagementDbContext(
            new DbContextOptionsBuilder<EngagementDbContext>()
                .UseSqlServer(DummySqlConn, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", EngagementDbContext.SchemaName))
                .Options));

        AssertContextParity(new ReportingDbContext(
            new DbContextOptionsBuilder<ReportingDbContext>()
                .UseSqlServer(DummySqlConn, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ReportingDbContext.SchemaName))
                .Options));

        AssertContextParity(new OutboxDbContext(
            new DbContextOptionsBuilder<OutboxDbContext>()
                .UseSqlServer(DummySqlConn, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", OutboxDbContext.SchemaName))
                .Options));
    }

    [Fact]
    public void IntegrationEventSerializer_PreservesOriginalEventIdOccurredOnUtcAndMetadata()
    {
        var eventId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 12, 11, 8, 30, 45, TimeSpan.Zero);
        var tenantId = Guid.NewGuid();
        var reviewId = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        var original = new ReviewCreatedIntegrationEvent(
            reviewId,
            storeId,
            Rating: 1,
            ReviewText: "Pin chai nhanh quá",
            ReviewCreatedAt: occurredAt)
        {
            EventId = eventId,
            OccurredOnUtc = occurredAt,
            TenantId = tenantId,
            CustomerName = "Nguyễn Bảo",
            ProductName = "Tai nghe Pro",
            StoreName = "HIGEN Flagship"
        };

        var json = IntegrationEventSerializer.Serialize(original);
        var deserialized = Assert.IsType<ReviewCreatedIntegrationEvent>(
            IntegrationEventSerializer.Deserialize(typeof(ReviewCreatedIntegrationEvent).FullName!, json, tenantId));

        Assert.Equal(eventId, deserialized.EventId);
        Assert.Equal(occurredAt, deserialized.OccurredOnUtc);
        Assert.Equal(tenantId, deserialized.TenantId);
        Assert.Equal("Nguyễn Bảo", deserialized.CustomerName);
        Assert.Equal("Tai nghe Pro", deserialized.ProductName);
        Assert.Equal("HIGEN Flagship", deserialized.StoreName);
    }

    [Fact]
    public async Task ReviewAnalyzedAutomationHandler_DistributedMode_MatchesSentimentFilteredRuleUsingAiSentiment()
    {
        using var context = new EngagementTestContext();
        var storeId = Guid.NewGuid();
        var reviewId = Guid.NewGuid();

        context.StoreLookup.Stores[storeId] = new StoreContractDto(storeId, "HIGEN Distributed Mall", 1, "SHOPEE", "CONNECTED");
        context.ReviewLookup.Reviews[reviewId] = new ReviewContractDto(
            reviewId,
            storeId,
            Rating: 3, // 3-star review would normally fallback to NEU if AI sentiment wasn't passed
            ReviewText: "Đóng gói tạm nhưng chất lượng tệ",
            DateTimeOffset.UtcNow,
            "ANALYZED",
            CustomerName: "Lê Minh",
            ProductName: "Bàn phím cơ",
            StoreName: "HIGEN Distributed Mall");

        var tmpl = await context.ResponseService.CreateTemplateAsync(new CreateTemplateRequest
        {
            StoreId = storeId,
            Title = "Mẫu xin lỗi AI NEG",
            ContentTemplate = "Chào {customer_name}, {store_name} rất tiếc về {product_name}."
        }, Guid.NewGuid());

        await context.ResponseService.CreateRuleAsync(new CreateRuleRequest
        {
            StoreId = storeId,
            RuleName = "Rule chỉ chạy khi AI phân tích là NEG",
            MinRating = 1,
            MaxRating = 5,
            ApplySentimentsJson = "[\"NEG\"]",
            ActionType = "AUTO_REPLY_IMMEDIATELY",
            SelectedTemplateId = tmpl.Id,
            AutoCreateTicket = true
        });

        var processor = new AutomationRuleProcessor(
            context.DbContext,
            context.ReviewLookup,
            context.StoreLookup,
            context.InferenceLookup,
            context.AiReply,
            NullLogger<AutomationRuleProcessor>.Instance,
            context.NotificationService);

        var handler = new ReviewAnalyzedAutomationHandler(processor, context.ReviewLookup);

        await handler.HandleAsync(new ReviewAnalyzedIntegrationEvent(
            reviewId,
            OverallSentiment: "NEG",
            Confidence: 0.94f,
            RootCause: "Chất lượng sản phẩm kém",
            SuggestedResponse: null,
            StoreId: storeId,
            Rating: 3));

        var reply = await context.DbContext.ReviewResponses.SingleAsync(r => r.ReviewId == reviewId);
        Assert.Contains("Lê Minh", reply.ResponseText);
        Assert.Contains("Bàn phím cơ", reply.ResponseText);
        Assert.Contains("HIGEN Distributed Mall", reply.ResponseText);

        var ticket = await context.DbContext.Tickets.SingleAsync(t => t.ReviewId == reviewId);
        Assert.Equal("OPEN", ticket.Status);
    }

    private sealed class LockStealingHandler(
        IServiceScopeFactory scopeFactory,
        Guid targetOutboxId,
        List<Guid> deliveredReviewIds) : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
    {
        public async Task HandleAsync(ReviewCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            deliveredReviewIds.Add(integrationEvent.ReviewId);

            // Simulate another worker taking ownership of the second queued message before loop reaches it
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();
            var second = await db.OutboxMessages.FirstOrDefaultAsync(m => m.Id == targetOutboxId, cancellationToken);
            if (second != null)
            {
                second.LockedBy = "other-stolen-worker";
                second.LockedUntilUtc = DateTimeOffset.UtcNow.AddMinutes(5);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }

    [Fact]
    public async Task OutboxRelayWorker_ProcessPendingBatch_SkipsMessageWhenLockStolenByAnotherWorker()
    {
        var dbName = $"OutboxLockSteal_{Guid.NewGuid()}";
        var review1 = Guid.NewGuid();
        var review2 = Guid.NewGuid();
        var outbox1Id = Guid.NewGuid();
        var outbox2Id = Guid.NewGuid();
        var delivered = new List<Guid>();

        var services = new ServiceCollection();
        services.AddDbContext<OutboxDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddTransient<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>>(sp =>
            new LockStealingHandler(sp.GetRequiredService<IServiceScopeFactory>(), outbox2Id, delivered));

        using var provider = services.BuildServiceProvider();
        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<OutboxDbContext>();
            var evt1 = new ReviewCreatedIntegrationEvent(review1, Guid.NewGuid(), 5, "Good 1", DateTimeOffset.UtcNow);
            var evt2 = new ReviewCreatedIntegrationEvent(review2, Guid.NewGuid(), 4, "Good 2", DateTimeOffset.UtcNow.AddSeconds(1));

            db.OutboxMessages.AddRange(
                new OutboxMessage
                {
                    Id = outbox1Id,
                    EventId = evt1.EventId,
                    EventType = typeof(ReviewCreatedIntegrationEvent).FullName!,
                    PayloadJson = IntegrationEventSerializer.Serialize(evt1),
                    OccurredOnUtc = DateTimeOffset.UtcNow.AddSeconds(-2)
                },
                new OutboxMessage
                {
                    Id = outbox2Id,
                    EventId = evt2.EventId,
                    EventType = typeof(ReviewCreatedIntegrationEvent).FullName!,
                    PayloadJson = IntegrationEventSerializer.Serialize(evt2),
                    OccurredOnUtc = DateTimeOffset.UtcNow.AddSeconds(-1)
                });
            await db.SaveChangesAsync();
        }

        var dispatcher = new LocalEventDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<LocalEventDispatcher>.Instance);

        var workerServices = new ServiceCollection();
        workerServices.AddDbContext<OutboxDbContext>(o => o.UseInMemoryDatabase(dbName));
        workerServices.AddSingleton(dispatcher);
        workerServices.AddTransient<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>>(sp =>
            new LockStealingHandler(sp.GetRequiredService<IServiceScopeFactory>(), outbox2Id, delivered));

        using var workerProvider = workerServices.BuildServiceProvider();
        var worker = new OutboxRelayWorker(
            workerProvider.GetRequiredService<IServiceScopeFactory>(),
            new MessagingOptions { UseRabbitMq = false, UseOutbox = true, BatchSize = 10 },
            NullLogger<OutboxRelayWorker>.Instance);

        var attempted = await worker.ProcessPendingBatchAsync();

        Assert.Equal(1, attempted);
        Assert.Equal([review1], delivered);

        using var checkScope = workerProvider.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<OutboxDbContext>();
        var first = await checkDb.OutboxMessages.SingleAsync(m => m.Id == outbox1Id);
        var second = await checkDb.OutboxMessages.SingleAsync(m => m.Id == outbox2Id);
        Assert.NotNull(first.ProcessedOnUtc);
        Assert.Null(second.ProcessedOnUtc);
        Assert.Equal("other-stolen-worker", second.LockedBy);
    }
}
