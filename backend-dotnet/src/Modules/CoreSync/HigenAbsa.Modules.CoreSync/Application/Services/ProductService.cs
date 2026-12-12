using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Application.DTOs;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Common;
using HigenAbsa.SharedKernel.Contracts;

namespace HigenAbsa.Modules.CoreSync.Application.Services;

public interface IProductService
{
    Task<PagedResult<ProductDto>> GetProductsAsync(int page, int pageSize, Guid? storeId, string? search);
    Task<ProductDetailDto?> GetProductByIdAsync(Guid id);
    Task<PagedResult<ReviewListDto>> GetProductReviewsAsync(Guid productId, int page, int pageSize, byte? rating, string? sentiment);
    Task<ProductSentimentSummaryDto?> GetProductSentimentSummaryAsync(Guid productId);
}

public class ProductService(CoreSyncDbContext db, IInferenceLookupContract inferenceLookup) : IProductService
{
    public async Task<PagedResult<ProductDto>> GetProductsAsync(
        int page, int pageSize, Guid? storeId, string? search)
    {
        var query = db.Products
            .Include(p => p.Store).ThenInclude(s => s!.Platform)
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(p => p.StoreId == storeId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                (p.Sku != null && p.Sku.ToLower().Contains(term)) ||
                p.PlatformProductId.ToLower().Contains(term));
        }

        int totalCount = await query.CountAsync();
        var products = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new ProductDto
            {
                Id = p.Id,
                StoreId = p.StoreId,
                StoreName = p.Store != null ? p.Store.StoreName : "",
                PlatformCode = p.Store != null && p.Store.Platform != null ? p.Store.Platform.Code : "",
                PlatformProductId = p.PlatformProductId,
                Sku = p.Sku,
                Name = p.Name,
                ImageUrl = p.ImageUrl,
                ProductUrl = p.ProductUrl,
                CategoryName = p.CategoryName,
                CreatedAt = p.CreatedAt,
                ReviewCount = db.Reviews.Count(r => r.ProductId == p.Id),
                AverageRating = db.Reviews.Where(r => r.ProductId == p.Id).Select(r => (double?)r.Rating).Average() ?? 0
            })
            .ToListAsync();

        return new PagedResult<ProductDto>(products, totalCount, page, pageSize);
    }

    public async Task<ProductDetailDto?> GetProductByIdAsync(Guid id)
    {
        var product = await db.Products
            .Include(p => p.Store).ThenInclude(s => s!.Platform)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null) return null;

        var stats = await GetRatingStatsAsync(id);

        return new ProductDetailDto
        {
            Id = product.Id,
            StoreId = product.StoreId,
            StoreName = product.Store != null ? product.Store.StoreName : "",
            PlatformCode = product.Store != null && product.Store.Platform != null ? product.Store.Platform.Code : "",
            PlatformProductId = product.PlatformProductId,
            Sku = product.Sku,
            Name = product.Name,
            ImageUrl = product.ImageUrl,
            ProductUrl = product.ProductUrl,
            CategoryName = product.CategoryName,
            CreatedAt = product.CreatedAt,
            ReviewCount = stats.Total,
            AverageRating = Math.Round(stats.Average, 1),
            PosCount = stats.Pos,
            NeuCount = stats.Neu,
            NegCount = stats.Neg
        };
    }

    private sealed record RatingStats(int Total, double Average, int Pos, int Neu, int Neg);

    /// <summary>P1-BE-03: Tính thống kê rating ngay trong SQL (GROUP BY) thay vì tải toàn bộ review lên RAM.</summary>
    private async Task<RatingStats> GetRatingStatsAsync(Guid productId)
    {
        var row = await db.Reviews
            .Where(r => r.ProductId == productId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Average = g.Average(r => (double)r.Rating),
                Pos = g.Count(r => r.Rating >= 4),
                Neu = g.Count(r => r.Rating == 3),
                Neg = g.Count(r => r.Rating <= 2)
            })
            .FirstOrDefaultAsync();

        return row == null
            ? new RatingStats(0, 0, 0, 0, 0)
            : new RatingStats(row.Total, row.Average, row.Pos, row.Neu, row.Neg);
    }

    public async Task<PagedResult<ReviewListDto>> GetProductReviewsAsync(
        Guid productId, int page, int pageSize, byte? rating, string? sentiment)
    {
        var query = db.Reviews
            .Include(r => r.Customer)
            .Include(r => r.Store)
            .Include(r => r.Product)
            .Where(r => r.ProductId == productId)
            .AsQueryable();

        if (rating.HasValue)
            query = query.Where(r => r.Rating == rating.Value);

        // Lọc sentiment TRƯỚC khi đếm/phân trang để totalCount và số phần tử mỗi trang luôn chính xác.
        if (!string.IsNullOrWhiteSpace(sentiment))
        {
            var candidateIds = await query.Select(r => r.Id).ToListAsync();
            var matchingIds = await inferenceLookup.GetReviewIdsBySentimentAsync(sentiment, false, candidateIds);
            query = query.Where(r => matchingIds.Contains(r.Id));
        }

        int totalCount = await query.CountAsync();
        var reviews = await query
            .OrderByDescending(r => r.ReviewCreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // 1 câu truy vấn batch (WHERE ReviewId IN (...)) thay vì N câu lặp.
        var analysesById = await inferenceLookup.GetAnalysesByReviewIdsAsync(reviews.Select(r => r.Id));

        var dtoList = new List<ReviewListDto>(reviews.Count);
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

    public async Task<ProductSentimentSummaryDto?> GetProductSentimentSummaryAsync(Guid productId)
    {
        var product = await db.Products.FindAsync(productId);
        if (product == null) return null;

        var stats = await GetRatingStatsAsync(productId);
        int total = stats.Total;
        double avgRating = stats.Average;

        int pos = stats.Pos;
        int neu = stats.Neu;
        int neg = stats.Neg;

        return new ProductSentimentSummaryDto
        {
            ProductId = product.Id,
            ProductName = product.Name,
            TotalReviews = total,
            AverageRating = Math.Round(avgRating, 1),
            Overall = new SentimentBreakdown
            {
                PosCount = pos,
                NeuCount = neu,
                NegCount = neg,
                PosPercent = total > 0 ? Math.Round(100.0 * pos / total, 1) : 0,
                NeuPercent = total > 0 ? Math.Round(100.0 * neu / total, 1) : 0,
                NegPercent = total > 0 ? Math.Round(100.0 * neg / total, 1) : 0
            }
        };
    }
}

