using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Messaging;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.Handlers;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;
using Xunit;

namespace HigenAbsa.UnitTests.Infrastructure;

public sealed class DistributedMessagingAndWorkerTests
{
    private sealed class RecordingReviewHandler(
        ConcurrentDictionary<Guid, Guid> deliveredTenantsByReviewId) : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
    {
        public Task HandleAsync(ReviewCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            // Xác minh AmbientTenantContext được khôi phục đúng theo từng Tenant trên message
            deliveredTenantsByReviewId[integrationEvent.ReviewId] = AmbientTenantContext.CurrentTenantId ?? Guid.Empty;
            return Task.CompletedTask;
        }
    }

    private sealed class AlwaysFailingReviewHandler : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
    {
        public Task HandleAsync(ReviewCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated broker failure");
    }

    private sealed class StubInferenceService : IInferenceService
    {
        public string ModelDir => "stub";
        public string ModelNameStr => "ViSoBERT-Stub";
        public int MaxLength => 256;
        public string Device => "cpu";
        public int BatchSize => 8;
        public bool NoDomainOverrides => false;

        public Task<List<PredictionResult>> PredictManyAsync(IReadOnlyList<string> texts, bool? noDomainOverrides = null)
            => Task.FromResult(texts.Select(BuildPrediction).ToList());

        public Task<PredictionResult> PredictOneAsync(string text, bool? noDomainOverrides = null)
            => Task.FromResult(BuildPrediction(text));

        private static PredictionResult BuildPrediction(string text)
        {
            var isNeg = text.Contains("lỗi", StringComparison.OrdinalIgnoreCase);
            return new PredictionResult
            {
                Text = text,
                NormalizedText = text,
                OverallSentiment = new OverallSentiment { Label = isNeg ? "NEG" : "POS", Score = 0.94f },
                AspectSentiments =
                [
                    new AspectSentimentEntry
                    {
                        Macro = "PRODUCT",
                        Micro = "CHẤT_LƯỢNG",
                        Sentiment = isNeg ? "NEG" : "POS",
                        AspectScore = 0.92f,
                        SentimentScore = 0.91f,
                        Evidence = isNeg ? "sản phẩm bị bung chỉ rách góc" : "chất lượng đẹp rất ưng"
                    }
                ],
                Insight = new InsightResult
                {
                    CustomerInsight = isNeg ? "Khách phàn nàn chất lượng" : "Khách hài lòng",
                    RootCause = isNeg ? "Bung chỉ" : "Chất lượng tốt",
                    BusinessRecommendation = isNeg ? "Đổi trả" : "Duy trì",
                    SuggestedSellerResponse = isNeg ? "Shop xin lỗi và hỗ trợ đổi mới ngay ạ." : "Cảm ơn bạn!"
                }
            };
        }
    }

    private sealed class RecordingEventBus : IInMemoryEventBus
    {
        public ConcurrentBag<IIntegrationEvent> Published { get; } = [];

        public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : class, IIntegrationEvent
        {
            Published.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTenantProvider(Guid tenantId) : ITenantProvider
    {
        public Guid CurrentTenantId => tenantId;
        public bool HasExplicitTenant => true;
        public bool IsSuperAdmin => false;
    }

    [Fact]
    public async Task OutboxRelayWorker_500Events_CrashAndRestart_RecoversZeroLostAndRestoresTenants()
    {
        var dbName = $"OutboxCrashTest_{Guid.NewGuid():N}";
        var root = new InMemoryDatabaseRoot();
        var delivered = new ConcurrentDictionary<Guid, Guid>();
        var tenantA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
        var tenantB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<OutboxDbContext>(opt => opt.UseInMemoryDatabase(dbName, root));
        var options = new MessagingOptions
        {
            UseOutbox = true,
            UseRabbitMq = false,
            BatchSize = 50,
            PollIntervalMs = 50,
            MaxRetries = 5,
            LockTimeoutSeconds = 5
        };
        services.AddSingleton(options);
        services.AddSingleton(delivered);
        services.AddSingleton<LocalEventDispatcher>();
        services.AddScoped<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>, RecordingReviewHandler>();

        using var provider = services.BuildServiceProvider();
        var dispatcher = provider.GetRequiredService<LocalEventDispatcher>();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        var busA = new TransactionalOutboxEventBus(
            scopeFactory,
            dispatcher,
            options,
            NullLogger<TransactionalOutboxEventBus>.Instance,
            new FixedTenantProvider(tenantA));
        var busB = new TransactionalOutboxEventBus(
            scopeFactory,
            dispatcher,
            options,
            NullLogger<TransactionalOutboxEventBus>.Instance,
            new FixedTenantProvider(tenantB));

        var expectedTenants = new Dictionary<Guid, Guid>();
        for (var i = 0; i < 500; i++)
        {
            var reviewId = Guid.NewGuid();
            var targetTenant = i % 2 == 0 ? tenantA : tenantB;
            expectedTenants[reviewId] = targetTenant;
            var bus = i % 2 == 0 ? busA : busB;
            await bus.PublishAsync(new ReviewCreatedIntegrationEvent(
                reviewId,
                Guid.NewGuid(),
                5,
                $"Review số {i}",
                DateTimeOffset.UtcNow));
        }

        // Worker #1 xử lý đúng 4 batch (= 200 events) rồi giả lập sập (dừng ngang)
        var worker1 = new OutboxRelayWorker(scopeFactory, options, NullLogger<OutboxRelayWorker>.Instance);
        for (var b = 0; b < 4; b++)
        {
            var processed = await worker1.ProcessPendingBatchAsync();
            Assert.Equal(50, processed);
        }
        Assert.Equal(200, delivered.Count);
        worker1.Dispose();

        // Worker #2 khởi động lại và chạy vòng ExecuteAsync cho tới khi xử lý nốt toàn bộ 300 events còn lại
        using var worker2 = new OutboxRelayWorker(scopeFactory, options, NullLogger<OutboxRelayWorker>.Instance);
        using var cts2 = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker2.StartAsync(cts2.Token);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (delivered.Count < 500 && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(25, cts2.Token);
        }

        await worker2.StopAsync(CancellationToken.None);

        Assert.Equal(500, delivered.Count);
        foreach (var kv in expectedTenants)
        {
            Assert.True(delivered.TryGetValue(kv.Key, out var observedTenant), $"Missing ReviewId {kv.Key}");
            Assert.Equal(kv.Value, observedTenant);
        }

        using var verifyScope = scopeFactory.CreateScope();
        var outboxDb = verifyScope.ServiceProvider.GetRequiredService<OutboxDbContext>();
        var totalRows = await outboxDb.OutboxMessages.CountAsync();
        var processedRows = await outboxDb.OutboxMessages.CountAsync(m => m.ProcessedOnUtc != null);
        var deadLetterRows = await outboxDb.OutboxMessages.CountAsync(m => m.IsDeadLettered);

        Assert.Equal(500, totalRows);
        Assert.Equal(500, processedRows);
        Assert.Equal(0, deadLetterRows);
    }

    [Fact]
    public async Task ParallelInferenceWorkers_ThreeReplicas_Process60ReviewsAnd15Duplicates_Idempotently()
    {
        var dbName = $"InferenceReplicas_{Guid.NewGuid():N}";
        var root = new InMemoryDatabaseRoot();
        var dbOptions = new DbContextOptionsBuilder<InferenceDbContext>()
            .UseInMemoryDatabase(dbName, root)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        var uniqueEvents = Enumerable.Range(0, 60)
            .Select(i => new ReviewCreatedIntegrationEvent(
                Guid.NewGuid(),
                Guid.NewGuid(),
                i % 2 == 0 ? 5 : 1,
                i % 2 == 0 ? $"Sản phẩm tốt #{i}" : $"Sản phẩm bị lỗi bung chỉ #{i}",
                DateTimeOffset.UtcNow))
            .ToList();

        // Chèn thêm 15 thông điệp trùng lặp (at-least-once delivery) chạy đồng thời qua 3 worker replicas
        var allDeliveries = uniqueEvents
            .Concat(uniqueEvents.Take(15))
            .OrderBy(_ => Guid.NewGuid())
            .ToList();

        var stubInference = new StubInferenceService();
        var recordingBus = new RecordingEventBus();

        await Parallel.ForEachAsync(
            allDeliveries,
            new ParallelOptions { MaxDegreeOfParallelism = 3 },
            async (evt, ct) =>
            {
                await using var db = new InferenceDbContext(dbOptions);
                var handler = new ReviewCreatedEventHandler(db, stubInference, recordingBus);
                await handler.HandleAsync(evt, ct);
            });

        await using var assertDb = new InferenceDbContext(dbOptions);
        var analysisCount = await assertDb.ReviewAIAnalyses.CountAsync();
        var distinctReviewIds = await assertDb.ReviewAIAnalyses.Select(a => a.ReviewId).Distinct().CountAsync();
        var keywordCount = await assertDb.ReviewKeywords.CountAsync();
        var analyzedEventsCount = recordingBus.Published.OfType<ReviewAnalyzedIntegrationEvent>().Count();

        Assert.Equal(60, analysisCount);
        Assert.Equal(60, distinctReviewIds);
        Assert.True(keywordCount >= 30);
        Assert.Equal(60, analyzedEventsCount);
    }

    [Fact]
    public async Task OutboxRelayWorker_FailingConsumer_AppliesExponentialBackoffAndMovesToDeadLetter()
    {
        var dbName = $"OutboxDlqTest_{Guid.NewGuid():N}";
        var root = new InMemoryDatabaseRoot();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<OutboxDbContext>(opt => opt.UseInMemoryDatabase(dbName, root));
        var options = new MessagingOptions
        {
            UseOutbox = true,
            UseRabbitMq = false,
            MaxRetries = 3,
            BatchSize = 10,
            LockTimeoutSeconds = 5
        };
        services.AddSingleton(options);
        services.AddSingleton<LocalEventDispatcher>();
        services.AddScoped<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>, AlwaysFailingReviewHandler>();

        using var provider = services.BuildServiceProvider();
        var dispatcher = provider.GetRequiredService<LocalEventDispatcher>();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        var bus = new TransactionalOutboxEventBus(
            scopeFactory,
            dispatcher,
            options,
            NullLogger<TransactionalOutboxEventBus>.Instance);

        var evt = new ReviewCreatedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), 1, "Lỗi nặng", DateTimeOffset.UtcNow);
        await bus.PublishAsync(evt);

        using var worker = new OutboxRelayWorker(scopeFactory, options, NullLogger<OutboxRelayWorker>.Instance);

        // Attempt 1 -> RetryCount = 1, NextRetryAtUtc ~ +2s
        Assert.Equal(1, await worker.ProcessPendingBatchAsync());
        Assert.Equal(0, await worker.ProcessPendingBatchAsync()); // Chưa tới hạn backoff -> không claim sớm

        await BackdateNextRetryAsync(scopeFactory, evt.EventId);

        // Attempt 2 -> RetryCount = 2, NextRetryAtUtc ~ +4s
        Assert.Equal(1, await worker.ProcessPendingBatchAsync());
        var afterAttempt2 = await GetMessageAsync(scopeFactory, evt.EventId);
        Assert.Equal(2, afterAttempt2.RetryCount);
        Assert.False(afterAttempt2.IsDeadLettered);
        Assert.NotNull(afterAttempt2.NextRetryAtUtc);
        Assert.True(afterAttempt2.NextRetryAtUtc > DateTimeOffset.UtcNow.AddSeconds(2));

        await BackdateNextRetryAsync(scopeFactory, evt.EventId);

        // Attempt 3 (= MaxRetries) -> IsDeadLettered = true
        Assert.Equal(1, await worker.ProcessPendingBatchAsync());
        var afterAttempt3 = await GetMessageAsync(scopeFactory, evt.EventId);
        Assert.Equal(3, afterAttempt3.RetryCount);
        Assert.True(afterAttempt3.IsDeadLettered);
        Assert.Null(afterAttempt3.ProcessedOnUtc);
        Assert.Null(afterAttempt3.NextRetryAtUtc);
        Assert.Contains("Simulated broker failure", afterAttempt3.LastError);

        // Không còn được relay nữa sau khi đã vào Dead-Letter
        Assert.Equal(0, await worker.ProcessPendingBatchAsync());
    }

    private static async Task BackdateNextRetryAsync(IServiceScopeFactory scopeFactory, Guid eventId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();
        var msg = await db.OutboxMessages.FirstAsync(m => m.EventId == eventId);
        msg.NextRetryAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
    }

    private static async Task<OutboxMessage> GetMessageAsync(IServiceScopeFactory scopeFactory, Guid eventId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();
        return await db.OutboxMessages.AsNoTracking().FirstAsync(m => m.EventId == eventId);
    }
}
