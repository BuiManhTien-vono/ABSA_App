using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Inference.Application.Services;

public sealed record KeywordBackfillResultDto(int ReviewsProcessed, int KeywordsInserted);

public interface IKeywordBackfillService
{
    Task<KeywordBackfillResultDto> BackfillMissingKeywordsAsync(CancellationToken ct = default);
}

/// <summary>
/// P2-INF-01: Trích xuất bổ sung từ khóa từ các ReviewAspects đã tồn tại trước đó trong CSDL.
/// </summary>
public sealed class KeywordBackfillService(InferenceDbContext db) : IKeywordBackfillService
{
    public async Task<KeywordBackfillResultDto> BackfillMissingKeywordsAsync(CancellationToken ct = default)
    {
        var existingKeywordReviewIds = await db.ReviewKeywords
            .AsNoTracking()
            .Select(k => k.ReviewId)
            .Distinct()
            .ToListAsync(ct);

        var existingSet = existingKeywordReviewIds.ToHashSet();

        var aspectsWithoutKeywords = await db.ReviewAspects
            .AsNoTracking()
            .Where(a => !string.IsNullOrEmpty(a.EvidenceText))
            .ToListAsync(ct);

        var grouped = aspectsWithoutKeywords
            .Where(a => !existingSet.Contains(a.ReviewId))
            .GroupBy(a => a.ReviewId)
            .ToList();

        if (grouped.Count == 0)
            return new KeywordBackfillResultDto(0, 0);

        int inserted = 0;
        foreach (var group in grouped)
        {
            var extracted = KeywordExtractor.ExtractFromEntities(group);
            foreach (var kw in extracted)
            {
                db.ReviewKeywords.Add(new ReviewKeyword
                {
                    ReviewId = group.Key,
                    Keyword = kw.Keyword,
                    Weight = kw.Weight
                });
                inserted++;
            }
        }

        if (inserted > 0)
            await db.SaveChangesAsync(ct);

        return new KeywordBackfillResultDto(grouped.Count, inserted);
    }
}

