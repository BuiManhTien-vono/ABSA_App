using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.Modules.Engagement.Application.Handlers;

/// <summary>
/// P2-ENG-02: Lắng nghe kết quả phân tích AI (bao gồm cả NEG và MIXED) để kích hoạt
/// bộ phát hiện đột biến tiêu cực theo cửa sổ thời gian.
/// </summary>
public sealed class EngagementReviewAnalyzedEventHandler(
    INegativeSpikeDetector spikeDetector) : IIntegrationEventHandler<ReviewAnalyzedIntegrationEvent>
{
    public async Task HandleAsync(
        ReviewAnalyzedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        if (!integrationEvent.StoreId.HasValue || integrationEvent.StoreId.Value == Guid.Empty)
            return;

        if (integrationEvent.OverallSentiment is not ("NEG" or "MIXED"))
            return;

        await spikeDetector.RecordAndCheckSpikeAsync(
            integrationEvent.StoreId.Value,
            integrationEvent.ReviewId,
            integrationEvent.OverallSentiment,
            integrationEvent.Rating,
            $"Đánh giá {integrationEvent.OverallSentiment}" + (integrationEvent.Rating.HasValue ? $" {integrationEvent.Rating} sao" : ""),
            integrationEvent.RootCause ?? "Phát hiện phản hồi tiêu cực/hỗn hợp từ AI.",
            cancellationToken);
    }
}

