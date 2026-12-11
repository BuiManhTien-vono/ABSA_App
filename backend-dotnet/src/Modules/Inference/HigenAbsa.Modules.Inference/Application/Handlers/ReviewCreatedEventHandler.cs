using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.SharedKernel.Domain;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Inference.Application.Handlers;

/// <summary>
/// Bộ lắng nghe sự kiện: Tự động chạy mô hình AI suy luận ViSoBERT
/// khi một đánh giá mới được tạo ra hoặc đồng bộ từ sàn.
/// </summary>
public sealed class ReviewCreatedEventHandler(
    InferenceDbContext db,
    IInferenceService inferenceService,
    IInMemoryEventBus eventBus,
    ITenantQuotaContract? quotaContract = null) : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
{
    private static readonly SemaphoreSlim[] StripedGates = Enumerable
        .Range(0, 256)
        .Select(_ => new SemaphoreSlim(1, 1))
        .ToArray();

    public async Task HandleAsync(
        ReviewCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var gate = StripedGates[(integrationEvent.ReviewId.GetHashCode() & 0x7FFFFFFF) % StripedGates.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            var existing = await db.ReviewAIAnalyses
                .AnyAsync(a => a.ReviewId == integrationEvent.ReviewId, cancellationToken);
            if (existing) return;

            bool quotaConsumed = false;
            if (quotaContract != null)
            {
                var allowed = await quotaContract.TryConsumeMonthlyQuotaAsync(db.CurrentTenantId, 1, cancellationToken);
                if (!allowed)
                    return;
                quotaConsumed = true;
            }

            var pred = await inferenceService.PredictOneAsync(integrationEvent.ReviewText);

            var aiAnalysis = new ReviewAIAnalysis
            {
                ReviewId = integrationEvent.ReviewId,
                OverallSentiment = pred.OverallSentiment.Label,
                SentimentScore = pred.OverallSentiment.Score,
                IsSpam = pred.Spam,
                IsIntentQa = pred.IntentQa,
                CustomerInsight = pred.Insight?.CustomerInsight,
                RootCause = pred.Insight?.RootCause,
                BusinessRecommendation = pred.Insight?.BusinessRecommendation,
                SuggestedSellerResponse = pred.Insight?.SuggestedSellerResponse,
                ModelVersion = "ViSoBERT-ABSA-v8",
                ProcessedAt = DateTimeOffset.UtcNow
            };
            db.ReviewAIAnalyses.Add(aiAnalysis);

            foreach (var aspect in pred.AspectSentiments)
            {
                db.ReviewAspects.Add(new ReviewAspect
                {
                    ReviewId = integrationEvent.ReviewId,
                    MacroCategory = aspect.Macro ?? Taxonomy.MicroToMacro.GetValueOrDefault(aspect.Micro, "OTHERS"),
                    MicroAspect = aspect.Micro,
                    Sentiment = aspect.Sentiment,
                    AspectScore = aspect.AspectScore,
                    AspectThreshold = aspect.AspectThreshold,
                    SentimentScore = aspect.SentimentScore,
                    SentimentThreshold = aspect.SentimentThreshold,
                    EvidenceText = aspect.Evidence,
                    EvidenceStart = aspect.EvidenceStart,
                    EvidenceEnd = aspect.EvidenceEnd,
                    EvidenceSource = aspect.EvidenceSource,
                    OverrideReason = aspect.OverrideReason
                });
            }

            var keywords = KeywordExtractor.ExtractFromPrediction(pred.AspectSentiments);
            foreach (var kw in keywords)
            {
                db.ReviewKeywords.Add(new ReviewKeyword
                {
                    ReviewId = integrationEvent.ReviewId,
                    Keyword = kw.Keyword,
                    Weight = kw.Weight
                });
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Bảo vệ idempotent khi nhiều worker replica chạy đồng thời chạm unique index IX_ReviewAIAnalysis_ReviewId
                if (await db.ReviewAIAnalyses.AsNoTracking().AnyAsync(a => a.ReviewId == integrationEvent.ReviewId, cancellationToken))
                {
                    if (quotaConsumed && quotaContract != null)
                    {
                        await quotaContract.RefundMonthlyQuotaAsync(db.CurrentTenantId, 1, CancellationToken.None);
                    }
                    return;
                }
                throw;
            }

            await eventBus.PublishAsync(new ReviewAnalyzedIntegrationEvent(
                integrationEvent.ReviewId,
                pred.OverallSentiment.Label,
                pred.OverallSentiment.Score,
                pred.Insight?.RootCause,
                pred.Insight?.SuggestedSellerResponse,
                integrationEvent.StoreId,
                integrationEvent.Rating), cancellationToken);

            if (pred.OverallSentiment.Label == "NEG" || integrationEvent.Rating <= 2)
            {
                var priority = TicketPriorityPolicy.FromRating(integrationEvent.Rating);
                var customerName = string.IsNullOrWhiteSpace(integrationEvent.CustomerName)
                    ? "Khách hàng"
                    : integrationEvent.CustomerName.Trim();
                await eventBus.PublishAsync(new NegativeReviewDetectedIntegrationEvent(
                    integrationEvent.ReviewId,
                    integrationEvent.StoreId,
                    customerName,
                    "",
                    $"Đánh giá tiêu cực {integrationEvent.Rating} sao",
                    integrationEvent.ReviewText,
                    priority), cancellationToken);
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
