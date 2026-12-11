using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Inference.Application.Services;

public sealed record PendingPredictionItem(PredictionResult Prediction, Guid TenantId);

/// <summary>
/// Hàng đợi lưu trữ kết quả suy luận AI bất đồng bộ dựa trên Bounded Channel&lt;T&gt;,
/// thay thế cơ chế fire-and-forget Task.Run không an toàn (bảo toàn TenantId).
/// </summary>
public interface IPredictionPersistenceQueue
{
    bool TryEnqueue(PredictionResult prediction, Guid? tenantId = null);
    int PendingCount { get; }
}

public sealed class PredictionPersistenceQueue : IPredictionPersistenceQueue
{
    private readonly Channel<PendingPredictionItem> _channel;

    public PredictionPersistenceQueue(int capacity = 2048)
    {
        _channel = Channel.CreateBounded<PendingPredictionItem>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ChannelReader<PendingPredictionItem> Reader => _channel.Reader;

    public int PendingCount => _channel.Reader.CanCount ? _channel.Reader.Count : 0;

    public bool TryEnqueue(PredictionResult prediction, Guid? tenantId = null)
    {
        ArgumentNullException.ThrowIfNull(prediction);
        var effectiveTenant = tenantId is Guid tid && tid != Guid.Empty
            ? tid
            : (AmbientTenantContext.CurrentTenantId ?? TenantConstants.DefaultTenantId);
        return _channel.Writer.TryWrite(new PendingPredictionItem(prediction, effectiveTenant));
    }
}

/// <summary>
/// BackgroundService tiêu thụ hàng đợi kết quả suy luận AI và ghi xuống SQL Server có retry,
/// đảm bảo xả sạch (graceful drain) khi ứng dụng dừng.
/// </summary>
public sealed class PredictionPersistenceWorker(
    PredictionPersistenceQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<PredictionPersistenceWorker> logger) : BackgroundService
{
    private const int MaxRetries = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("PredictionPersistenceWorker started.");

        await foreach (var item in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await PersistWithRetryAsync(item, stoppingToken);
        }
    }

    private async Task PersistWithRetryAsync(PendingPredictionItem item, CancellationToken ct)
    {
        var prediction = item.Prediction;
        for (int attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                using var tenantCtx = AmbientTenantContext.Use(item.TenantId);
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<InferenceDbContext>();

                var reviewId = Guid.NewGuid();
                var aiAnalysis = new ReviewAIAnalysis
                {
                    ReviewId = reviewId,
                    OverallSentiment = prediction.OverallSentiment.Label,
                    SentimentScore = prediction.OverallSentiment.Score,
                    IsSpam = prediction.Spam,
                    IsIntentQa = prediction.IntentQa,
                    CustomerInsight = prediction.Insight?.CustomerInsight,
                    RootCause = prediction.Insight?.RootCause,
                    BusinessRecommendation = prediction.Insight?.BusinessRecommendation,
                    SuggestedSellerResponse = prediction.Insight?.SuggestedSellerResponse,
                    ModelVersion = "ViSoBERT-ABSA-v8",
                    ProcessedAt = DateTimeOffset.UtcNow
                };
                db.ReviewAIAnalyses.Add(aiAnalysis);

                foreach (var a in prediction.AspectSentiments)
                {
                    db.ReviewAspects.Add(new ReviewAspect
                    {
                        ReviewId = reviewId,
                        MacroCategory = a.Macro ?? Taxonomy.MicroToMacro.GetValueOrDefault(a.Micro, "OTHERS"),
                        MicroAspect = a.Micro,
                        Sentiment = a.Sentiment,
                        AspectScore = a.AspectScore,
                        AspectThreshold = a.AspectThreshold,
                        SentimentScore = a.SentimentScore,
                        SentimentThreshold = a.SentimentThreshold,
                        EvidenceText = a.Evidence,
                        EvidenceStart = a.EvidenceStart,
                        EvidenceEnd = a.EvidenceEnd,
                        EvidenceSource = a.EvidenceSource,
                        OverrideReason = a.OverrideReason
                    });
                }

                foreach (var kw in KeywordExtractor.ExtractFromPrediction(prediction.AspectSentiments))
                {
                    db.ReviewKeywords.Add(new ReviewKeyword
                    {
                        ReviewId = reviewId,
                        Keyword = kw.Keyword,
                        Weight = kw.Weight
                    });
                }

                await db.SaveChangesAsync(ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (attempt < MaxRetries)
            {
                logger.LogWarning(ex,
                    "Transient failure persisting prediction (attempt {Attempt}/{MaxRetries}). Retrying...",
                    attempt, MaxRetries);
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to persist prediction after {MaxRetries} attempts.", MaxRetries);
            }
        }
    }
}
