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

    public async Task<IReadOnlyList<Guid>> GetReviewIdsBySentimentAsync(
        string sentiment, bool includeMixed = false,
        IEnumerable<Guid>? candidateReviewIds = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sentiment)) return [];

        var normalized = sentiment.Trim().ToUpperInvariant();
        var mixedToo = includeMixed && normalized == "NEG";

        var query = db.ReviewAIAnalyses.AsNoTracking()
            .Where(a => a.OverallSentiment == normalized || (mixedToo && a.OverallSentiment == "MIXED"));

        if (candidateReviewIds != null)
        {
            var candidates = candidateReviewIds.Distinct().ToList();
            if (candidates.Count == 0) return [];
            query = query.Where(a => candidates.Contains(a.ReviewId));
        }

        return await query.Select(a => a.ReviewId).Distinct().ToListAsync(cancellationToken);
    }

    public async Task<InferenceDetailContractDto?> GetDetailByReviewIdAsync(
        Guid reviewId, CancellationToken cancellationToken = default)
    {
        var analysis = await db.ReviewAIAnalyses.AsNoTracking()
            .Where(a => a.ReviewId == reviewId)
            .OrderByDescending(a => a.ProcessedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (analysis == null) return null;

        var aspects = await db.ReviewAspects.AsNoTracking()
            .Where(a => a.ReviewId == reviewId)
            .OrderBy(a => a.Id)
            .Select(a => new InferenceAspectContractDto(
                a.Id, a.MacroCategory, a.MicroAspect, a.Sentiment,
                a.AspectScore, a.SentimentScore, a.EvidenceText, a.OverrideReason))
            .ToListAsync(cancellationToken);

        var keywords = await db.ReviewKeywords.AsNoTracking()
            .Where(k => k.ReviewId == reviewId)
            .OrderByDescending(k => k.Weight)
            .Select(k => new InferenceKeywordContractDto(k.Id, k.Keyword, k.Weight))
            .ToListAsync(cancellationToken);

        return new InferenceDetailContractDto(
            analysis.Id, analysis.ReviewId, analysis.OverallSentiment, analysis.SentimentScore,
            analysis.IsSpam, analysis.IsIntentQa, analysis.CustomerInsight, analysis.RootCause,
            analysis.BusinessRecommendation, analysis.SuggestedSellerResponse,
            analysis.ModelVersion, analysis.ProcessedAt, aspects, keywords);
    }
}
