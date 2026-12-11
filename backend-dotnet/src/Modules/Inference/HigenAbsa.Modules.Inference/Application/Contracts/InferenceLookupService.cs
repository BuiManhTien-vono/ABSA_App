using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;

namespace HigenAbsa.Modules.Inference.Application.Contracts;

public class InferenceLookupService(InferenceDbContext db) : IInferenceLookupContract
{
    public async Task<InferenceSummaryContractDto?> GetAnalysisByReviewIdAsync(
        Guid reviewId, CancellationToken cancellationToken = default)
    {
        var analysis = await db.ReviewAIAnalyses
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.ReviewId == reviewId, cancellationToken);

        if (analysis == null) return null;

        return new InferenceSummaryContractDto(
            analysis.ReviewId,
            analysis.OverallSentiment,
            analysis.SentimentScore,
            analysis.RootCause,
            analysis.SuggestedSellerResponse);
    }

    public async Task<Dictionary<Guid, InferenceSummaryContractDto>> GetAnalysesByReviewIdsAsync(
        IEnumerable<Guid> reviewIds, CancellationToken cancellationToken = default)
    {
        var ids = reviewIds.Distinct().ToList();
        if (ids.Count == 0) return [];

        var rows = await db.ReviewAIAnalyses
            .AsNoTracking()
            .Where(a => ids.Contains(a.ReviewId))
            .Select(a => new InferenceSummaryContractDto(
                a.ReviewId, a.OverallSentiment, a.SentimentScore, a.RootCause, a.SuggestedSellerResponse))
            .ToListAsync(cancellationToken);

        // Một review có thể bị phân tích lại nhiều lần: giữ bản ghi đầu tiên để tránh trùng khóa.
        var result = new Dictionary<Guid, InferenceSummaryContractDto>();
        foreach (var row in rows) result.TryAdd(row.ReviewId, row);
        return result;
    }

    public async Task<IReadOnlyList<Guid>> GetReviewIdsByKeywordAsync(
        string keyword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return [];

        var term = keyword.Trim().ToLowerInvariant();
        return await db.ReviewKeywords
            .AsNoTracking()
            .Where(k => k.Keyword.ToLower().Contains(term))
            .Select(k => k.ReviewId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
