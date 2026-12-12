using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Application.DTOs;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Common;
using HigenAbsa.SharedKernel.Contracts;

namespace HigenAbsa.Modules.CoreSync.Application.Services;

public interface IReviewService
{
    Task<PagedResult<ReviewListDto>> GetReviewsAsync(
        int page, int pageSize,
        Guid? storeId, Guid? productId,
        byte? rating, string? sentiment,
        string? status, string? search,
        bool includeMixed = false);
    Task<ReviewDetailDto?> GetReviewByIdAsync(Guid id);
    Task<ReviewListDto?> UpdateReviewStatusAsync(Guid id, string status);
}

public class ReviewService(CoreSyncDbContext db, IInferenceLookupContract inferenceLookup) : IReviewService
{
    public async Task<PagedResult<ReviewListDto>> GetReviewsAsync(
        int page, int pageSize,
        Guid? storeId, Guid? productId,
        byte? rating, string? sentiment,
        string? status, string? search,
        bool includeMixed = false)
    {
        if (rating.HasValue && (rating.Value < 1 || rating.Value > 5))
            throw new ArgumentOutOfRangeException(nameof(rating), "Rating must be between 1 and 5.");

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Reviews
            .Include(r => r.Store)
            .Include(r => r.Product)
            .Include(r => r.Customer)
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(r => r.StoreId == storeId.Value);

        if (productId.HasValue)
            query = query.Where(r => r.ProductId == productId.Value);

        if (rating.HasValue)
            query = query.Where(r => r.Rating == rating.Value);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(r => r.Status == status.ToUpper());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.ToLower();
            var keywordMatchIds = await inferenceLookup.GetReviewIdsByKeywordAsync(search);
            query = query.Where(r =>
                (r.CommentText != null && r.CommentText.ToLower().Contains(term)) ||
                r.PlatformReviewId.ToLower().Contains(term) ||
                keywordMatchIds.Contains(r.Id));
        }

        if (!string.IsNullOrWhiteSpace(sentiment))
        {
            // P1-BE-03: Module Inference trả về danh sách ReviewId khớp sentiment (SQL), CoreSync lọc + đếm + phân trang trong SQL.
            var matchingIds = await inferenceLookup.GetReviewIdsBySentimentAsync(sentiment, includeMixed);
            query = query.Where(r => matchingIds.Contains(r.Id));
        }

        int totalCount = await query.CountAsync();
        var reviews = await query
            .OrderByDescending(r => r.ReviewCreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var analysesById = await inferenceLookup.GetAnalysesByReviewIdsAsync(reviews.Select(r => r.Id));
        var dtoList = new List<ReviewListDto>();
        foreach (var r in reviews)
        {
            analysesById.TryGetValue(r.Id, out var analysis);
            dtoList.Add(new ReviewListDto
            {
                Id = r.Id,
                PlatformReviewId = r.PlatformReviewId,
                Rating = r.Rating,
                CommentText = r.CommentText,
                Status = r.Status,
                ReviewCreatedAt = r.ReviewCreatedAt,
                OverallSentiment = analysis?.OverallSentiment,
                SentimentScore = analysis?.Confidence,
                StoreName = r.Store?.StoreName,
                ProductName = r.Product?.Name,
                CustomerName = r.Customer?.DisplayName
            });
        }

        return new PagedResult<ReviewListDto>(dtoList, totalCount, page, pageSize);
    }

    public async Task<ReviewDetailDto?> GetReviewByIdAsync(Guid id)
    {
        var review = await db.Reviews
            .Include(r => r.Store)
            .Include(r => r.Product)
            .Include(r => r.Customer)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (review == null) return null;

        // REQ-REM-03: lấy chi tiết AI thật (Id, ProcessedAt, Aspects, Keywords) thay vì tạo giả.
        var detail = await inferenceLookup.GetDetailByReviewIdAsync(id);
        var analysis = detail == null ? await inferenceLookup.GetAnalysisByReviewIdAsync(id) : null;
        var overallSentiment = detail?.OverallSentiment ?? analysis?.OverallSentiment;
        var confidence = detail?.Confidence ?? analysis?.Confidence;

        return new ReviewDetailDto
        {
            Id = review.Id,
            StoreId = review.StoreId,
            ProductId = review.ProductId,
            CustomerId = review.CustomerId,
            PlatformReviewId = review.PlatformReviewId,
            OrderIdOnPlatform = review.OrderIdOnPlatform,
            Rating = review.Rating,
            CommentText = review.CommentText,
            MediaUrlsJson = review.MediaUrlsJson,
            Status = review.Status,
            ReviewCreatedAt = review.ReviewCreatedAt,
            SyncedAt = review.SyncedAt,
            StoreName = review.Store?.StoreName,
            ProductName = review.Product?.Name,
            CustomerName = review.Customer?.DisplayName,
            OverallSentiment = overallSentiment,
            SentimentScore = confidence,
            IsSpam = detail?.IsSpam ?? false,
            AiAnalysis = detail != null
                ? new ReviewAIAnalysisDto
                {
                    Id = detail.AnalysisId,
                    OverallSentiment = detail.OverallSentiment,
                    SentimentScore = detail.Confidence,
                    IsSpam = detail.IsSpam,
                    IsIntentQa = detail.IsIntentQa,
                    CustomerInsight = detail.CustomerInsight,
                    RootCause = detail.RootCause,
                    BusinessRecommendation = detail.BusinessRecommendation,
                    SuggestedSellerResponse = detail.SuggestedResponse,
                    ModelVersion = detail.ModelVersion,
                    ProcessedAt = detail.ProcessedAt
                }
                : analysis == null ? null : new ReviewAIAnalysisDto
                {
                    Id = Guid.Empty,
                    OverallSentiment = analysis.OverallSentiment,
                    SentimentScore = analysis.Confidence,
                    RootCause = analysis.RootCause,
                    SuggestedSellerResponse = analysis.SuggestedResponse,
                    ProcessedAt = review.SyncedAt
                },
            Aspects = detail?.Aspects.Select(a => new ReviewAspectDto
            {
                Id = a.Id,
                MacroCategory = a.MacroCategory,
                MicroAspect = a.MicroAspect,
                Sentiment = a.Sentiment,
                AspectScore = a.AspectScore,
                SentimentScore = a.SentimentScore,
                EvidenceText = a.EvidenceText,
                OverrideReason = a.OverrideReason
            }).ToList() ?? [],
            Keywords = detail?.Keywords.Select(k => new ReviewKeywordDto
            {
                Id = k.Id,
                Keyword = k.Keyword,
                Weight = k.Weight
            }).ToList() ?? []
        };
    }

    public async Task<ReviewListDto?> UpdateReviewStatusAsync(Guid id, string status)
    {
        var allowedStatuses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "PENDING", "REPLIED", "FAILED", "SKIPPED" };
        if (string.IsNullOrWhiteSpace(status) || !allowedStatuses.Contains(status.Trim()))
            throw new ArgumentException($"Invalid review status: '{status}'. Allowed statuses are: PENDING, REPLIED, FAILED, SKIPPED.");

        var review = await db.Reviews
            .Include(r => r.Store)
            .Include(r => r.Product)
            .Include(r => r.Customer)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (review == null) return null;

        review.Status = status.ToUpper();
        review.MarkUpdated();
        await db.SaveChangesAsync();

        var analysis = await inferenceLookup.GetAnalysisByReviewIdAsync(id);

        return new ReviewListDto
        {
            Id = review.Id,
            PlatformReviewId = review.PlatformReviewId,
            Rating = review.Rating,
            CommentText = review.CommentText,
            Status = review.Status,
            ReviewCreatedAt = review.ReviewCreatedAt,
            StoreName = review.Store?.StoreName,
            ProductName = review.Product?.Name,
            CustomerName = review.Customer?.DisplayName,
            OverallSentiment = analysis?.OverallSentiment,
            SentimentScore = analysis?.Confidence
        };
    }
}

