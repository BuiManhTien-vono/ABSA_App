using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Infrastructure.Tenancy;
using HigenAbsa.Modules.CoreSync.Application.Contracts;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Handlers;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Application.Validators;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Endpoints;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.Handlers;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Application.Services;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Domain;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;
using HigenAbsa.UnitTests.Modules.CoreSync.Fixtures;
using HigenAbsa.UnitTests.Modules.Engagement.Fixtures;
using Xunit;

namespace HigenAbsa.UnitTests.Infrastructure;

public sealed class Wave2PipelineAndWorkersTests
{
    private sealed class CapturingEventBus : IInMemoryEventBus
    {
        public List<IIntegrationEvent> Events { get; } = [];
        public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : class, IIntegrationEvent
        {
            Events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class StubMixedInferenceService : IInferenceService
    {
        public string ModelDir => "stub";
        public string ModelNameStr => "Stub";
        public int MaxLength => 256;
        public string Device => "cpu";
        public int BatchSize => 8;
        public bool NoDomainOverrides => false;

        public Task<PredictionResult> PredictOneAsync(string text, bool? noDomainOverrides = null)
            => Task.FromResult(Build(text));

        public Task<List<PredictionResult>> PredictManyAsync(IReadOnlyList<string> texts, bool? noDomainOverrides = null)
            => Task.FromResult(texts.Select(Build).ToList());

        private static PredictionResult Build(string text)
        {
            var label = text.Contains("MIXED", StringComparison.OrdinalIgnoreCase) ? "MIXED"
                : text.Contains("POS", StringComparison.OrdinalIgnoreCase) ? "POS"
                : "NEG";
            return new PredictionResult
            {
                Text = text,
                NormalizedText = text,
                OverallSentiment = new OverallSentiment { Label = label, Score = 0.91f },
                AspectSentiments =
                [
                    new AspectSentimentEntry
                    {
                        Macro = "PRODUCT",
                        Micro = "CHẤT_LƯỢNG",
                        Sentiment = label == "POS" ? "POS" : "NEG",
                        AspectScore = 0.9f,
                        SentimentScore = 0.9f,
                        Evidence = "đóng gói móp hộp"
                    }
                ],
                Insight = new InsightResult
                {
                    CustomerInsight = "Insight",
                    RootCause = "Móp hộp",
                    BusinessRecommendation = "Bọc kỹ",
                    SuggestedSellerResponse = "Shop xin lỗi ạ."
                }
            };
        }
    }

    private sealed class FakeDirectory(params Guid[] tenantIds) : ITenantDirectoryContract
    {
        public Task<IReadOnlyList<Guid>> GetActiveTenantIdsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Guid>>(tenantIds);
    }

    private sealed class TenantScopedUserLookup(Dictionary<Guid, List<UserContractDto>> byTenant) : IUserLookupContract
    {
        public Task<UserContractDto?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<UserContractDto?>(null);

        public Task<UserContractDto?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
            => Task.FromResult<UserContractDto?>(null);

        public Task<List<UserContractDto>> GetActiveUsersByRolesAsync(IEnumerable<string> roles, CancellationToken cancellationToken = default)
        {
            var tid = AmbientTenantContext.CurrentTenantId ?? TenantConstants.DefaultTenantId;
            return Task.FromResult(byTenant.TryGetValue(tid, out var list) ? list : []);
        }
    }

    private sealed class SpyDigestEmailSender : IEmailSender
    {
        public List<(Guid? AmbientTenant, List<string> To)> Calls { get; } = [];
        public Task SendAsync(
            IEnumerable<string> toEmails,
            string subject,
            string htmlBody,
            IEnumerable<EmailAttachment>? attachments = null,
            CancellationToken ct = default)
        {
            Calls.Add((AmbientTenantContext.CurrentTenantId, toEmails.ToList()));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task MultiTenantWorkers_SlaEscalationAndDelayedDispatch_ProcessBothTenantsWithoutCrossLeakOrSpam()
    {
        var tenantA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000010");
        var tenantB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000020");
        var dbName = $"WorkerTenantDb_{Guid.NewGuid():N}";
        var hub = new SpyNotificationHubContext();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITenantProvider, HttpTenantProvider>();
        services.AddSingleton<TenantSaveChangesInterceptor>();
        services.AddDbContext<EngagementDbContext>((sp, opt) =>
        {
            opt.UseInMemoryDatabase(dbName);
            opt.AddInterceptors(sp.GetRequiredService<TenantSaveChangesInterceptor>());
        });
        services.AddSingleton<Microsoft.AspNetCore.SignalR.IHubContext<NotificationHub>>(hub);
        services.AddScoped<INotificationService>(sp => new NotificationService(
            sp.GetRequiredService<EngagementDbContext>(),
            hub));
        services.AddScoped<ITicketService>(sp => new TicketService(
            sp.GetRequiredService<EngagementDbContext>(),
            new FakeUserLookup(),
            new FakeStoreLookup(),
            new FakeReviewLookup(),
            new FakeInferenceLookup(),
            sp.GetRequiredService<INotificationService>(),
            sp.GetRequiredService<IServiceScopeFactory>()));

        using var sp = services.BuildServiceProvider();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();

        Guid tIdA, tIdB, respIdA, respIdB;
        var now = DateTimeOffset.UtcNow;

        using (AmbientTenantContext.Use(tenantA))
        using (var s = scopeFactory.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<EngagementDbContext>();
            tIdA = Guid.NewGuid();
            respIdA = Guid.NewGuid();
            db.Tickets.Add(new Ticket
            {
                Id = tIdA,
                TenantId = tenantA,
                ReviewId = Guid.NewGuid(),
                StoreId = Guid.NewGuid(),
                Title = "Ticket A",
                Priority = "MEDIUM",
                Status = "OPEN",
                DueAt = now.AddMinutes(-10),
                IsSlaBreached = false
            });
            db.ReviewResponses.Add(new ReviewResponse
            {
                Id = respIdA,
                TenantId = tenantA,
                ReviewId = Guid.NewGuid(),
                ResponseText = "Reply A",
                Status = "QUEUED",
                SentAt = now.AddMinutes(-1)
            });
            await db.SaveChangesAsync();
        }

        using (AmbientTenantContext.Use(tenantB))
        using (var s = scopeFactory.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<EngagementDbContext>();
            tIdB = Guid.NewGuid();
            respIdB = Guid.NewGuid();
            db.Tickets.Add(new Ticket
            {
                Id = tIdB,
                TenantId = tenantB,
                ReviewId = Guid.NewGuid(),
                StoreId = Guid.NewGuid(),
                Title = "Ticket B",
                Priority = "HIGH",
                Status = "OPEN",
                DueAt = now.AddMinutes(-5),
                IsSlaBreached = false
            });
            db.ReviewResponses.Add(new ReviewResponse
            {
                Id = respIdB,
                TenantId = tenantB,
                ReviewId = Guid.NewGuid(),
                ResponseText = "Reply B",
                Status = "QUEUED",
                SentAt = now.AddMinutes(-1)
            });
            await db.SaveChangesAsync();
        }

        using (var runScope = scopeFactory.CreateScope())
        {
            var ticketSvc = runScope.ServiceProvider.GetRequiredService<ITicketService>();
            Assert.Equal(2, await ticketSvc.EscalateOverdueTicketsAsync(now));
            Assert.Equal(0, await ticketSvc.EscalateOverdueTicketsAsync(now)); // không spam lần 2
        }

        using var delayedWorker = new DelayedReplyDispatchWorker(scopeFactory, NullLogger<DelayedReplyDispatchWorker>.Instance);
        Assert.Equal(2, await delayedWorker.DispatchDueRepliesAsync(now));
        Assert.Equal(0, await delayedWorker.DispatchDueRepliesAsync(now));

        Assert.Equal(2, hub.SentMessages.Count);
        Assert.Contains(hub.SentMessages, m => m.Group == NotificationHub.TenantAllStaffGroup(tenantA));
        Assert.Contains(hub.SentMessages, m => m.Group == NotificationHub.TenantAllStaffGroup(tenantB));

        using var verifyScope = scopeFactory.CreateScope();
        var vDb = verifyScope.ServiceProvider.GetRequiredService<EngagementDbContext>();
        var allTickets = await vDb.Tickets.IgnoreQueryFilters().ToListAsync();
        Assert.True(allTickets.Single(t => t.Id == tIdA).IsSlaBreached);
        Assert.Equal("HIGH", allTickets.Single(t => t.Id == tIdA).Priority);
        Assert.True(allTickets.Single(t => t.Id == tIdB).IsSlaBreached);
        Assert.Equal("URGENT", allTickets.Single(t => t.Id == tIdB).Priority);

        var allResponses = await vDb.ReviewResponses.IgnoreQueryFilters().ToListAsync();
        Assert.All(allResponses, r => Assert.Equal("SENT", r.Status));
    }

    [Fact]
    public async Task PredictionPersistenceWorker_PreservesTenantIdAcrossEnqueuedPredictions()
    {
        var tenantB = Guid.Parse("bbbbbbbb-1234-1234-1234-123456789012");
        var dbName = $"PredPersistTenant_{Guid.NewGuid():N}";
        var queue = new PredictionPersistenceQueue(16);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITenantProvider, HttpTenantProvider>();
        services.AddSingleton<TenantSaveChangesInterceptor>();
        services.AddDbContext<InferenceDbContext>((sp, opt) =>
        {
            opt.UseInMemoryDatabase(dbName);
            opt.AddInterceptors(sp.GetRequiredService<TenantSaveChangesInterceptor>());
        });

        using var sp = services.BuildServiceProvider();
        var worker = new PredictionPersistenceWorker(
            queue,
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PredictionPersistenceWorker>.Instance);

        var pred = new PredictionResult
        {
            Text = "Hàng rất tốt",
            NormalizedText = "hàng rất tốt",
            OverallSentiment = new OverallSentiment { Label = "POS", Score = 0.95f },
            AspectSentiments =
            [
                new AspectSentimentEntry { Macro = "PRODUCT", Micro = "CHẤT_LƯỢNG", Sentiment = "POS", Evidence = "hàng tốt" }
            ]
        };

        Assert.True(queue.TryEnqueue(pred, tenantB));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(cts.Token);
        using var verifyScope = sp.CreateScope();
        var infDb = verifyScope.ServiceProvider.GetRequiredService<InferenceDbContext>();

        var deadline = DateTimeOffset.UtcNow.AddSeconds(3);
        while (!await infDb.ReviewAIAnalyses.IgnoreQueryFilters().AnyAsync() && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(25);
        }
        await worker.StopAsync(CancellationToken.None);

        var saved = await infDb.ReviewAIAnalyses.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(tenantB, saved.TenantId);
    }

    [Fact]
    public async Task ExcelIngestionAndPriorityPolicy_PersistsCoreSyncReviews_FiresMixedAnalyzedAnd2StarAlert()
    {
        var csDbOpt = new DbContextOptionsBuilder<CoreSyncDbContext>().UseInMemoryDatabase($"CS_{Guid.NewGuid():N}").Options;
        var infDbOpt = new DbContextOptionsBuilder<InferenceDbContext>().UseInMemoryDatabase($"INF_{Guid.NewGuid():N}").Options;

        await using var csDb = new CoreSyncDbContext(csDbOpt);
        await using var infDb = new InferenceDbContext(infDbOpt);
        var ingestion = new CoreSyncReviewIngestionService(csDb);
        var eventBus = new CapturingEventBus();
        var excelSvc = new ExcelAnalysisService(
            new StubMixedInferenceService(),
            infDb,
            eventBus,
            NullLogger<ExcelAnalysisService>.Instance,
            ingestion);

        var csv = "content,rating,customer_name,product_name\n\"[MIXED] Giao nhanh nhưng hộp móp\",3,Lan Anh,Tai nghe\n\"[POS] Hàng tạm\",2,Minh Tú,Tai nghe";
        await using var ms = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await excelSvc.ProcessExcelStreamAsync(ms, "test.csv", saveToDb: true);

        Assert.Equal(2, result.TotalRows);
        Assert.Equal(2, await csDb.Reviews.CountAsync());
        Assert.Equal(1, await csDb.StoreConnections.CountAsync(s => s.StoreCodeOnPlatform == "EXCEL_IMPORT"));
        Assert.Equal(2, await infDb.ReviewAIAnalyses.CountAsync());
        Assert.Equal(2, eventBus.Events.OfType<ReviewCreatedIntegrationEvent>().Count());
        Assert.Equal(2, eventBus.Events.OfType<ReviewAnalyzedIntegrationEvent>().Count());
        Assert.Contains(eventBus.Events.OfType<ReviewAnalyzedIntegrationEvent>(), e => e.OverallSentiment == "MIXED");

        // Đánh giá 2 sao dù AI trả về POS vẫn phải phát NegativeReviewDetected với Priority = HIGH
        var negEvents = eventBus.Events.OfType<NegativeReviewDetectedIntegrationEvent>().ToList();
        var twoStarAlert = Assert.Single(negEvents);
        Assert.Equal("HIGH", twoStarAlert.Priority);
        Assert.Equal("Minh Tú", twoStarAlert.CustomerName);

        // Kiểm chứng TicketPriorityPolicy đầy đủ 1..5 sao
        Assert.Equal("URGENT", TicketPriorityPolicy.FromRating(1));
        Assert.Equal("HIGH", TicketPriorityPolicy.FromRating(2));
        Assert.Equal("MEDIUM", TicketPriorityPolicy.FromRating(3));
        Assert.Equal("LOW", TicketPriorityPolicy.FromRating(4));
        Assert.Equal("LOW", TicketPriorityPolicy.FromRating(5));
    }

    [Fact]
    public async Task WeeklyDigest_IteratesMultipleTenants_AndSchedulesConfiguredDayOfWeek()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var spyEmail = new SpyDigestEmailSender();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITenantProvider, HttpTenantProvider>();
        services.AddDbContext<ReportingDbContext>(o => o.UseInMemoryDatabase($"RepDigest_{Guid.NewGuid():N}"));
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IBiReportExportService, BiReportExportService>();
        services.AddSingleton<IEmailSender>(spyEmail);
        services.AddSingleton<ITenantDirectoryContract>(new FakeDirectory(tenantA, tenantB));
        services.AddSingleton<IUserLookupContract>(new TenantScopedUserLookup(new Dictionary<Guid, List<UserContractDto>>
        {
            [tenantA] = [new UserContractDto(Guid.NewGuid(), "Admin A", "adminA@higen.vn", "ADMIN", true)],
            [tenantB] = [new UserContractDto(Guid.NewGuid(), "Admin B", "adminB@higen.vn", "ADMIN", true)]
        }));

        using var sp = services.BuildServiceProvider();
        var worker = new WeeklyDigestSchedulerWorker(
            sp.GetRequiredService<IServiceScopeFactory>(),
            new WeeklyDigestOptions { Enabled = true, DayOfWeek = "Friday", Hour = 9, Minute = 30 },
            NullLogger<WeeklyDigestSchedulerWorker>.Instance);

        var thursday = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        var next = worker.ComputeNextRunUtc(thursday).ToOffset(TimeSpan.FromHours(7));
        Assert.Equal(DayOfWeek.Friday, next.DayOfWeek);
        Assert.Equal(9, next.Hour);
        Assert.Equal(30, next.Minute);

        var sent = await worker.SendWeeklyDigestAsync(DateTimeOffset.UtcNow);
        Assert.Equal(2, sent);
        Assert.Equal(2, spyEmail.Calls.Count);
        Assert.Equal(["adminA@higen.vn"], spyEmail.Calls[0].To);
        Assert.Equal(["adminB@higen.vn"], spyEmail.Calls[1].To);
    }

    [Fact]
    public void TemplateRenderer_And_EngagementValidators_HandleDottedPlaceholdersAndRejectInvalidRules()
    {
        var stripped = TemplateRenderer.StripUnresolvedPlaceholders("Xin chào {{customer.name}} {unused-tag} từ {{store_name}}!");
        Assert.Equal("Xin chào từ !", stripped);

        var ruleValidator = new CreateRuleRequestValidator();
        Assert.False(ruleValidator.Validate(new CreateRuleRequest
        {
            RuleName = "Bad Delayed",
            ActionType = "AUTO_REPLY_DELAYED",
            DelayMinutes = 0
        }).IsValid);
        Assert.False(ruleValidator.Validate(new CreateRuleRequest
        {
            RuleName = "Bad Action",
            ActionType = "AUTO_REPLY"
        }).IsValid);
        Assert.True(ruleValidator.Validate(new CreateRuleRequest
        {
            RuleName = "Good Rule",
            ActionType = "AUTO_REPLY_DELAYED",
            DelayMinutes = 10
        }).IsValid);

        var respValidator = new SendResponseRequestValidator();
        Assert.False(respValidator.Validate(new SendResponseRequest { ResponseText = new string('a', 501) }).IsValid);
        Assert.True(respValidator.Validate(new SendResponseRequest { ResponseText = "Cảm ơn bạn!" }).IsValid);
    }
}
