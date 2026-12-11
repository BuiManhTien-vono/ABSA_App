using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Handlers;

/// <summary>
/// P2-ENG-00: Bộ xử lý tự động phản hồi khi có đánh giá mới ở chế độ Single-Process / InMemory.
/// Chuyển tiếp logic sang AutomationRuleProcessor để tránh trùng lặp với ReviewAnalyzedAutomationHandler.
/// </summary>
public sealed class ReviewCreatedEventHandler(
    EngagementDbContext db,
    IReviewLookupContract? reviewLookup = null,
    IStoreLookupContract? storeLookup = null,
    IInferenceLookupContract? inferenceLookup = null,
    IAiReplyContract? aiReply = null,
    ILogger<ReviewCreatedEventHandler>? logger = null,
    INotificationService? notificationService = null) : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
{
    public Task HandleAsync(
        ReviewCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var processor = new AutomationRuleProcessor(
            db,
            reviewLookup,
            storeLookup,
            inferenceLookup,
            aiReply,
            logger as ILogger<AutomationRuleProcessor>,
            notificationService);

        return processor.ProcessAsync(
            reviewId: integrationEvent.ReviewId,
            storeId: integrationEvent.StoreId,
            rating: integrationEvent.Rating,
            reviewText: integrationEvent.ReviewText,
            knownSentiment: null,
            customerName: integrationEvent.CustomerName,
            productName: integrationEvent.ProductName,
            storeName: integrationEvent.StoreName,
            cancellationToken: cancellationToken);
    }
}
