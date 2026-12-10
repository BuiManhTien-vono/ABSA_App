using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.SharedKernel.Contracts;

namespace HigenAbsa.Modules.Inference.Application.Contracts;

/// <summary>
/// P2-ENG-00: Cung cấp câu trả lời ngữ cảnh từ Hybrid ABSA + LLM (HC-04) cho Engagement Module
/// thông qua hợp đồng IAiReplyContract trong SharedKernel.
/// </summary>
public sealed class AiReplyContractService(
    IInferenceService inferenceService,
    IGenerativeReplyService llmService) : IAiReplyContract
{
    public async Task<AiReplyContractDto?> GenerateReplyAsync(
        string reviewText,
        int rating,
        string? customerName = null,
        string? productName = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reviewText))
            return null;

        var prediction = await inferenceService.PredictOneAsync(reviewText);
        var (insight, usedLlm) = await llmService.EnhanceInsightAsync(
            prediction,
            customerName: customerName,
            productName: productName,
            rating: rating,
            forceLlm: true,
            ct: cancellationToken);

        var safeReply = Postprocess.TruncateToWordBoundary(insight.SuggestedSellerResponse ?? "", 500);
        return new AiReplyContractDto(safeReply, usedLlm, insight.Source);
    }
}

