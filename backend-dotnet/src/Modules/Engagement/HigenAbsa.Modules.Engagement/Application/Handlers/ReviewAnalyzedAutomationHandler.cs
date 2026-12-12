using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.Modules.Engagement.Application.Handlers;

/// <summary>
/// P3-SAAS-02: Ở chế độ Distributed RabbitMQ (Messaging:DisableLocalInferenceConsumer=true),
/// Engagement đợi kết quả phân tích AI thật từ InferenceWorker trước khi khớp AutomationRule.
/// </summary>
public sealed class ReviewAnalyzedAutomationHandler(
    AutomationRuleProcessor processor,
    IReviewLookupContract? reviewLookup = null) : IIntegrationEventHandler<ReviewAnalyzedIntegrationEvent>
{
    public async Task HandleAsync(
        ReviewAnalyzedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var review = reviewLookup != null
            ? await reviewLookup.GetByIdAsync(integrationEvent.ReviewId, cancellationToken)
            : null;

        var storeId = review?.StoreId ?? integrationEvent.StoreId ?? Guid.Empty;
        if (storeId == Guid.Empty)
            return;

        await processor.ProcessAsync(
            reviewId: integrationEvent.ReviewId,
            storeId: storeId,
            rating: review?.Rating ?? integrationEvent.Rating ?? 3,
            reviewText: review?.ReviewText ?? string.Empty,
            knownSentiment: integrationEvent.OverallSentiment,
            customerName: review?.CustomerName,
            productName: review?.ProductName,
            storeName: review?.StoreName,
            cancellationToken: cancellationToken);
    }
}

