using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Infrastructure;

namespace HigenAbsa.Modules.Reporting.Application.Services;

public class DashboardService(
    ReportingDbContext db,
    IMemoryCache? cache = null) : IDashboardService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);

    public Task<DashboardKpiDto> GetKpiAsync(DateTime? dateFrom, DateTime? dateTo, Guid? storeId = null, string? platformCode = null)
    {
        var normPlatform = NormalizePlatformCode(platformCode);
        var cacheKey = $"dashboard:kpi:{db.CurrentTenantId:N}:{storeId:N}:{normPlatform}:{dateFrom:O}:{dateTo:O}";
        return GetOrCreateCachedAsync(cacheKey, () => ComputeKpiAsync(dateFrom, dateTo, storeId, normPlatform));
    }

    private async Task<DashboardKpiDto> ComputeKpiAsync(DateTime? dateFrom, DateTime? dateTo, Guid? storeId, string? platformCode)
    {
        var now = DateTimeOffset.UtcNow;
        var todayStart = new DateTimeOffset(now.Year, now.Month, now.Day, 0, 0, 0, TimeSpan.Zero);
        var yesterdayStart = todayStart.AddDays(-1);
        var allowedStoreIds = await ResolveStoreIdsAsync(storeId, platformCode);

        var baseReviews = db.ReadReviews.AsNoTracking().AsQueryable();
        if (allowedStoreIds != null) baseReviews = baseReviews.Where(r => r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value));

        var reviewsQuery = baseReviews;
        if (dateFrom.HasValue) reviewsQuery = reviewsQuery.Where(r => r.ReviewCreatedAt >= dateFrom.Value);
        if (dateTo.HasValue) reviewsQuery = reviewsQuery.Where(r => r.ReviewCreatedAt <= dateTo.Value);

        var totalReviews = await reviewsQuery.CountAsync();
        var todayReviews = await baseReviews.CountAsync(r => r.ReviewCreatedAt >= todayStart);
        var yesterdayReviews = await baseReviews.CountAsync(r =>
            r.ReviewCreatedAt >= yesterdayStart && r.ReviewCreatedAt < todayStart);

        var todayChangePercent = yesterdayReviews > 0
            ? Math.Round(100.0 * (todayReviews - yesterdayReviews) / yesterdayReviews, 1)
            : todayReviews > 0 ? 100.0 : 0;

        // Sentiment breakdown
        var baseAnalyses = allowedStoreIds != null
            ? from a in db.ReadAnalyses.AsNoTracking()
              join r in db.ReadReviews.AsNoTracking() on a.ReviewId equals r.Id
              where r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value)
              select a
            : db.ReadAnalyses.AsNoTracking().AsQueryable();

        var aiQuery = baseAnalyses;
        if (dateFrom.HasValue) aiQuery = aiQuery.Where(a => a.ProcessedAt >= dateFrom.Value);
        if (dateTo.HasValue) aiQuery = aiQuery.Where(a => a.ProcessedAt <= dateTo.Value);

        var sentimentCounts = await aiQuery
            .GroupBy(a => a.OverallSentiment)
            .Select(g => new { Sentiment = g.Key, Count = g.Count() })
            .ToListAsync();

        var totalAnalyzed = sentimentCounts.Sum(s => s.Count);
        var posCount = sentimentCounts.FirstOrDefault(s => s.Sentiment == "POS")?.Count ?? 0;
        var neuCount = sentimentCounts.FirstOrDefault(s => s.Sentiment == "NEU")?.Count ?? 0;
        var negCount = sentimentCounts.FirstOrDefault(s => s.Sentiment == "NEG")?.Count ?? 0;

        // Previous period POS comparison
        var prevWeekStart = now.AddDays(-14);
        var prevWeekEnd = now.AddDays(-7);
        var prevPosCount = await baseAnalyses.CountAsync(a =>
            a.OverallSentiment == "POS" && a.ProcessedAt >= prevWeekStart && a.ProcessedAt < prevWeekEnd);
        var currPosCount = await baseAnalyses.CountAsync(a =>
            a.OverallSentiment == "POS" && a.ProcessedAt >= prevWeekEnd);
        var posChangePercent = prevPosCount > 0
            ? Math.Round(100.0 * (currPosCount - prevPosCount) / prevPosCount, 1) : 0;

        var productsQuery = db.ReadProducts.AsNoTracking().AsQueryable();
        if (allowedStoreIds != null) productsQuery = productsQuery.Where(p => allowedStoreIds.Contains(p.StoreId));

        var storesQuery = db.ReadStores.AsNoTracking().Where(s => s.Status == "CONNECTED");
        if (allowedStoreIds != null) storesQuery = storesQuery.Where(s => allowedStoreIds.Contains(s.Id));

        var openTickets = allowedStoreIds != null
            ? await (from t in db.ReadTickets.AsNoTracking()
                     join r in db.ReadReviews.AsNoTracking() on t.ReviewId equals r.Id
                     where (t.Status == "OPEN" || t.Status == "IN_PROGRESS")
                           && r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value)
                     select t).CountAsync()
            : await db.ReadTickets.AsNoTracking().CountAsync(t => t.Status == "OPEN" || t.Status == "IN_PROGRESS");

        return new DashboardKpiDto
        {
            TotalReviews = totalReviews,
            TodayReviews = todayReviews,
            TodayChangePercent = todayChangePercent,
            PosPercent = totalAnalyzed > 0 ? Math.Round(100.0 * posCount / totalAnalyzed, 1) : 0,
            NeuPercent = totalAnalyzed > 0 ? Math.Round(100.0 * neuCount / totalAnalyzed, 1) : 0,
            NegPercent = totalAnalyzed > 0 ? Math.Round(100.0 * negCount / totalAnalyzed, 1) : 0,
            PosChangePercent = posChangePercent,
            TotalProducts = await productsQuery.CountAsync(),
            ConnectedStores = await storesQuery.CountAsync(),
            OpenTickets = openTickets
        };
    }

    public Task<List<SentimentTrendDto>> GetSentimentTrendAsync(
        DateTime? dateFrom, DateTime? dateTo, string groupBy, Guid? storeId = null, string? platformCode = null)
    {
        var normPlatform = NormalizePlatformCode(platformCode);
        var cacheKey = $"dashboard:trend:{db.CurrentTenantId:N}:{storeId:N}:{normPlatform}:{dateFrom:O}:{dateTo:O}:{groupBy}";
        return GetOrCreateCachedAsync(cacheKey, () => ComputeSentimentTrendAsync(dateFrom, dateTo, groupBy, storeId, normPlatform));
    }

    private async Task<List<SentimentTrendDto>> ComputeSentimentTrendAsync(
        DateTime? dateFrom, DateTime? dateTo, string groupBy, Guid? storeId, string? platformCode)
    {
        var from = dateFrom.HasValue ? new DateTimeOffset(dateFrom.Value, TimeSpan.Zero) : DateTimeOffset.UtcNow.AddDays(-30);
        var to = dateTo.HasValue ? new DateTimeOffset(dateTo.Value, TimeSpan.Zero) : DateTimeOffset.UtcNow;
        var allowedStoreIds = await ResolveStoreIdsAsync(storeId, platformCode);

        var analysesQuery = allowedStoreIds != null
            ? from a in db.ReadAnalyses.AsNoTracking()
              join r in db.ReadReviews.AsNoTracking() on a.ReviewId equals r.Id
              where r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value)
              select a
            : db.ReadAnalyses.AsNoTracking().AsQueryable();

        // Đẩy nhóm theo ngày (Year/Month/Day + Sentiment) xuống SQL thay vì kéo toàn bộ bản ghi lên RAM
        var dailyBuckets = await analysesQuery
            .Where(a => a.ProcessedAt >= from && a.ProcessedAt <= to)
            .GroupBy(a => new
            {
                a.ProcessedAt.Year,
                a.ProcessedAt.Month,
                a.ProcessedAt.Day,
                a.OverallSentiment
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                Sentiment = g.Key.OverallSentiment,
                Count = g.Count()
            })
            .ToListAsync();

        var mode = (groupBy ?? "day").ToLowerInvariant();
        var grouped = dailyBuckets.GroupBy(b =>
        {
            var date = new DateTime(b.Year, b.Month, b.Day, 0, 0, 0, DateTimeKind.Utc);
            return mode switch
            {
                "week" => date.AddDays(-(int)date.DayOfWeek).ToString("yyyy-MM-dd"),
                "month" => date.ToString("yyyy-MM"),
                _ => date.ToString("yyyy-MM-dd")
            };
        });

        return grouped
            .Select(g =>
            {
                int pos = g.Where(x => x.Sentiment == "POS").Sum(x => x.Count);
                int neu = g.Where(x => x.Sentiment == "NEU").Sum(x => x.Count);
                int neg = g.Where(x => x.Sentiment == "NEG").Sum(x => x.Count);
                return new SentimentTrendDto
                {
                    Date = g.Key,
                    PosCount = pos,
                    NeuCount = neu,
                    NegCount = neg,
                    TotalCount = g.Sum(x => x.Count)
                };
            })
            .OrderBy(t => t.Date)
            .ToList();
    }

    public Task<List<PlatformDistributionDto>> GetPlatformDistributionAsync(
        DateTime? dateFrom, DateTime? dateTo, Guid? storeId = null, string? platformCode = null)
    {
        var normPlatform = NormalizePlatformCode(platformCode);
        var cacheKey = $"dashboard:platform-dist:{db.CurrentTenantId:N}:{storeId:N}:{normPlatform}:{dateFrom:O}:{dateTo:O}";
        return GetOrCreateCachedAsync(cacheKey, () => ComputePlatformDistributionAsync(dateFrom, dateTo, storeId, normPlatform));
    }

    private async Task<List<PlatformDistributionDto>> ComputePlatformDistributionAsync(
        DateTime? dateFrom, DateTime? dateTo, Guid? storeId, string? platformCode)
    {
        var allowedStoreIds = await ResolveStoreIdsAsync(storeId, platformCode);
        var query = from r in db.ReadReviews.AsNoTracking()
                    join s in db.ReadStores.AsNoTracking() on r.StoreId equals (Guid?)s.Id
                    join p in db.ReadPlatforms.AsNoTracking() on s.PlatformId equals p.Id
                    select new { r.StoreId, r.ReviewCreatedAt, p.Code, p.Name };

        if (allowedStoreIds != null) query = query.Where(r => r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value));
        if (dateFrom.HasValue) query = query.Where(r => r.ReviewCreatedAt >= dateFrom.Value);
        if (dateTo.HasValue) query = query.Where(r => r.ReviewCreatedAt <= dateTo.Value);

        var distribution = await query
            .GroupBy(x => new { x.Code, x.Name })
            .Select(g => new { g.Key.Code, g.Key.Name, Count = g.Count() })
            .ToListAsync();

        var total = distribution.Sum(d => d.Count);

        return distribution.Select(d => new PlatformDistributionDto
        {
            PlatformCode = d.Code,
            PlatformName = d.Name,
            ReviewCount = d.Count,
            Percentage = total > 0 ? Math.Round(100.0 * d.Count / total, 1) : 0
        }).OrderByDescending(d => d.ReviewCount).ToList();
    }

    public Task<List<NegativeSpikeDto>> GetNegativeSpikesAsync(int days, Guid? storeId = null, string? platformCode = null)
    {
        var clampedDays = Math.Clamp(days, 1, 365);
        var normPlatform = NormalizePlatformCode(platformCode);
        var cacheKey = $"dashboard:neg-spikes:{db.CurrentTenantId:N}:{storeId:N}:{normPlatform}:{clampedDays}";
        return GetOrCreateCachedAsync(cacheKey, () => ComputeNegativeSpikesAsync(clampedDays, storeId, normPlatform));
    }

    private async Task<List<NegativeSpikeDto>> ComputeNegativeSpikesAsync(int days, Guid? storeId, string? platformCode)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-days);
        var allowedStoreIds = await ResolveStoreIdsAsync(storeId, platformCode);

        // 1. Nhóm trực tiếp dưới DB lấy top 10 sản phẩm có nhiều đánh giá tiêu cực nhất
        var topNegative = await (
            from a in db.ReadAnalyses.AsNoTracking()
            join r in db.ReadReviews.AsNoTracking() on a.ReviewId equals r.Id
            join p in db.ReadProducts.AsNoTracking() on r.ProductId equals p.Id
            join s in db.ReadStores.AsNoTracking() on r.StoreId equals (Guid?)s.Id
            where a.OverallSentiment == "NEG" && a.ProcessedAt >= since && r.ProductId != null
                  && (allowedStoreIds == null || (r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value)))
            group a by new { ProductId = p.Id, ProductName = p.Name, StoreName = s.StoreName } into g
            orderby g.Count() descending
            select new
            {
                g.Key.ProductId,
                g.Key.ProductName,
                g.Key.StoreName,
                NegCount = g.Count()
            })
            .Take(10)
            .ToListAsync();

        if (topNegative.Count == 0)
            return [];

        // 2. Truy vấn theo lô 1 lần duy nhất cho tổng số đánh giá của top 10 sản phẩm (khắc phục lỗi N+1 query)
        var productIds = topNegative.Select(x => (Guid?)x.ProductId).Distinct().ToList();
        var totalsByProduct = await db.ReadReviews.AsNoTracking()
            .Where(r => r.ProductId != null && productIds.Contains(r.ProductId) && r.ReviewCreatedAt >= since)
            .GroupBy(r => r.ProductId!.Value)
            .Select(g => new { ProductId = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.ProductId, x => x.Total);

        return topNegative.Select(item =>
        {
            var total = totalsByProduct.GetValueOrDefault(item.ProductId, 0);
            return new NegativeSpikeDto
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                StoreName = item.StoreName,
                NegCount = item.NegCount,
                TotalReviews = total,
                NegPercent = total > 0 ? Math.Round(100.0 * item.NegCount / total, 1) : 0
            };
        }).ToList();
    }

    public async Task<List<RecentReviewDto>> GetRecentReviewsAsync(
        int count, Guid? storeId = null, string? platformCode = null, DateTime? dateFrom = null, DateTime? dateTo = null)
    {
        count = Math.Clamp(count, 1, 50);
        var allowedStoreIds = await ResolveStoreIdsAsync(storeId, NormalizePlatformCode(platformCode));

        var recentQuery = db.ReadReviews.AsNoTracking().AsQueryable();
        if (allowedStoreIds != null) recentQuery = recentQuery.Where(r => r.StoreId.HasValue && allowedStoreIds.Contains(r.StoreId.Value));
        if (dateFrom.HasValue)
        {
            var fromOffset = new DateTimeOffset(DateTime.SpecifyKind(dateFrom.Value, DateTimeKind.Utc));
            recentQuery = recentQuery.Where(r => r.ReviewCreatedAt >= fromOffset);
        }
        if (dateTo.HasValue)
        {
            var toOffset = new DateTimeOffset(DateTime.SpecifyKind(dateTo.Value, DateTimeKind.Utc));
            recentQuery = recentQuery.Where(r => r.ReviewCreatedAt <= toOffset);
        }

        var recentReviews = await recentQuery
            .OrderByDescending(r => r.ReviewCreatedAt)
            .Take(count)
            .ToListAsync();

        var reviewIds = recentReviews.Select(r => r.Id).ToList();
        var productIds = recentReviews.Where(r => r.ProductId.HasValue).Select(r => r.ProductId!.Value).Distinct().ToList();
        var storeIds = recentReviews.Where(r => r.StoreId.HasValue).Select(r => r.StoreId!.Value).Distinct().ToList();
        var customerIds = recentReviews.Where(r => r.CustomerId.HasValue).Select(r => r.CustomerId!.Value).Distinct().ToList();

        var analyses = await db.ReadAnalyses.AsNoTracking()
            .Where(a => reviewIds.Contains(a.ReviewId))
            .ToDictionaryAsync(a => a.ReviewId, a => a.OverallSentiment);

        var products = await db.ReadProducts.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name);

        var stores = await db.ReadStores.AsNoTracking()
            .Where(s => storeIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.StoreName);

        var customers = await db.ReadCustomers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name ?? "");

        return recentReviews.Select(r => new RecentReviewDto
        {
            Id = r.Id,
            CommentText = r.CommentText,
            Rating = (byte)r.Rating,
            OverallSentiment = analyses.TryGetValue(r.Id, out var sent) ? sent : null,
            CustomerName = r.CustomerId.HasValue && customers.TryGetValue(r.CustomerId.Value, out var cName) ? cName : null,
            ProductName = r.ProductId.HasValue && products.TryGetValue(r.ProductId.Value, out var pName) ? pName : null,
            StoreName = r.StoreId.HasValue && stores.TryGetValue(r.StoreId.Value, out var sName) ? sName : null,
            ReviewCreatedAt = r.ReviewCreatedAt
        }).ToList();
    }

    public Task<List<AspectSummaryDto>> GetAspectSummaryAsync(
        Guid? storeId = null,
        int? maxItems = 15,
        DateTime? dateFrom = null,
        DateTime? dateTo = null,
        string? platformCode = null)
    {
        var normPlatform = NormalizePlatformCode(platformCode);
        var cacheKey = $"dashboard:aspects:{db.CurrentTenantId:N}:{storeId}:{normPlatform}:{maxItems}:{dateFrom:O}:{dateTo:O}";
        return GetOrCreateCachedAsync(cacheKey, () => ComputeAspectSummaryAsync(storeId, maxItems, dateFrom, dateTo, normPlatform));
    }

    private async Task<List<AspectSummaryDto>> ComputeAspectSummaryAsync(
        Guid? storeId,
        int? maxItems,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? platformCode)
    {
        var allowedStoreIds = await ResolveStoreIdsAsync(storeId, platformCode);
        var query = from a in db.ReadAspects.AsNoTracking()
                    join r in db.ReadReviews.AsNoTracking() on a.ReviewId equals r.Id
                    select new { a.MacroCategory, a.MicroAspect, a.Sentiment, r.StoreId, r.ReviewCreatedAt };

        if (allowedStoreIds != null)
        {
            query = query.Where(x => x.StoreId.HasValue && allowedStoreIds.Contains(x.StoreId.Value));
        }

        if (dateFrom.HasValue)
        {
            var fromOffset = new DateTimeOffset(DateTime.SpecifyKind(dateFrom.Value, DateTimeKind.Utc));
            query = query.Where(x => x.ReviewCreatedAt >= fromOffset);
        }

        if (dateTo.HasValue)
        {
            var effectiveTo = dateTo.Value.TimeOfDay == TimeSpan.Zero
                ? dateTo.Value.Date.AddDays(1).AddTicks(-1)
                : dateTo.Value;
            var toOffset = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
            query = query.Where(x => x.ReviewCreatedAt <= toOffset);
        }

        var groupedQuery = query
            .GroupBy(a => new { a.MacroCategory, a.MicroAspect })
            .Select(g => new AspectSummaryDto
            {
                MacroCategory = g.Key.MacroCategory,
                MicroAspect = g.Key.MicroAspect,
                TotalMentions = g.Count(),
                PositiveMentions = g.Count(x => x.Sentiment == "POS"),
                NeutralMentions = g.Count(x => x.Sentiment == "NEU"),
                NegativeMentions = g.Count(x => x.Sentiment == "NEG")
            })
            .OrderByDescending(a => a.TotalMentions);

        return maxItems.HasValue
            ? await groupedQuery.Take(Math.Clamp(maxItems.Value, 1, 100)).ToListAsync()
            : await groupedQuery.ToListAsync();
    }

    public Task<List<KeywordAnalyticsDto>> GetKeywordAnalyticsAsync(
        Guid? storeId = null,
        string? platformCode = null,
        DateTime? from = null,
        DateTime? to = null,
        string? sentiment = null,
        int top = 30)
    {
        var clampedTop = Math.Clamp(top, 1, 100);
        var normPlatform = string.IsNullOrWhiteSpace(platformCode) ? null : platformCode.Trim().ToUpperInvariant();
        var normSentiment = string.IsNullOrWhiteSpace(sentiment) || sentiment.Equals("ALL", StringComparison.OrdinalIgnoreCase)
            ? null
            : sentiment.Trim().ToUpperInvariant();

        var cacheKey = $"dashboard:keywords:{db.CurrentTenantId:N}:{storeId}:{normPlatform}:{from:O}:{to:O}:{normSentiment}:{clampedTop}";
        return GetOrCreateCachedAsync(cacheKey, () => ComputeKeywordAnalyticsAsync(
            storeId, normPlatform, from, to, normSentiment, clampedTop));
    }

    private async Task<List<KeywordAnalyticsDto>> ComputeKeywordAnalyticsAsync(
        Guid? storeId,
        string? platformCode,
        DateTime? from,
        DateTime? to,
        string? sentiment,
        int top)
    {
        var query = from k in db.ReadKeywords.AsNoTracking()
                    join r in db.ReadReviews.AsNoTracking() on k.ReviewId equals r.Id
                    join a in db.ReadAnalyses.AsNoTracking() on k.ReviewId equals a.ReviewId
                    select new
                    {
                        k.Keyword,
                        k.Weight,
                        r.StoreId,
                        r.ReviewCreatedAt,
                        a.OverallSentiment
                    };

        if (storeId.HasValue)
            query = query.Where(x => x.StoreId == storeId.Value);

        if (from.HasValue)
        {
            var fromOffset = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
            query = query.Where(x => x.ReviewCreatedAt >= fromOffset);
        }

        if (to.HasValue)
        {
            var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero
                ? to.Value.Date.AddDays(1).AddTicks(-1)
                : to.Value;
            var toOffset = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
            query = query.Where(x => x.ReviewCreatedAt <= toOffset);
        }

        if (!string.IsNullOrEmpty(platformCode))
        {
            var codes = platformCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var matchingStoreIds = await (
                from s in db.ReadStores.AsNoTracking()
                join p in db.ReadPlatforms.AsNoTracking() on s.PlatformId equals p.Id
                where codes.Contains(p.Code.ToUpper())
                select s.Id).ToListAsync();

            query = query.Where(x => x.StoreId.HasValue && matchingStoreIds.Contains(x.StoreId.Value));
        }

        if (!string.IsNullOrEmpty(sentiment))
        {
            if (sentiment == "NEG")
                query = query.Where(x => x.OverallSentiment == "NEG" || x.OverallSentiment == "MIXED");
            else
                query = query.Where(x => x.OverallSentiment == sentiment);
        }

        var aggregated = await query
            .GroupBy(x => x.Keyword)
            .Select(g => new
            {
                Keyword = g.Key,
                OccurrenceCount = g.Count(),
                AvgWeight = g.Average(x => (double)x.Weight),
                NegCount = g.Count(x => x.OverallSentiment == "NEG" || x.OverallSentiment == "MIXED"),
                PosCount = g.Count(x => x.OverallSentiment == "POS"),
                NeuCount = g.Count(x => x.OverallSentiment == "NEU")
            })
            .OrderByDescending(x => x.OccurrenceCount)
            .ThenByDescending(x => x.AvgWeight)
            .Take(top)
            .ToListAsync();

        return aggregated.Select(x =>
        {
            string dominant = x.NegCount >= x.PosCount && x.NegCount >= x.NeuCount ? "NEG"
                : x.PosCount >= x.NeuCount ? "POS"
                : "NEU";

            return new KeywordAnalyticsDto
            {
                Keyword = x.Keyword,
                OccurrenceCount = x.OccurrenceCount,
                AvgWeight = Math.Round(x.AvgWeight, 3),
                NegativeRatio = x.OccurrenceCount > 0 ? Math.Round((double)x.NegCount / x.OccurrenceCount, 3) : 0,
                DominantSentiment = dominant
            };
        }).ToList();
    }

    private static string? NormalizePlatformCode(string? platformCode)
    {
        if (string.IsNullOrWhiteSpace(platformCode))
            return null;

        var parts = platformCode
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.ToUpperInvariant())
            .Distinct()
            .OrderBy(p => p)
            .ToArray();

        return parts.Length > 0 ? string.Join(',', parts) : null;
    }

    private async Task<List<Guid>?> ResolveStoreIdsAsync(Guid? storeId, string? platformCode)
    {
        if (storeId.HasValue)
            return [storeId.Value];

        if (string.IsNullOrWhiteSpace(platformCode))
            return null;

        var codes = platformCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return await (
            from s in db.ReadStores.AsNoTracking()
            join p in db.ReadPlatforms.AsNoTracking() on s.PlatformId equals p.Id
            where codes.Contains(p.Code.ToUpper())
            select s.Id).ToListAsync();
    }

    private async Task<T> GetOrCreateCachedAsync<T>(string key, Func<Task<T>> factory)
    {
        if (cache == null)
            return await factory();

        if (cache.TryGetValue(key, out T? cached) && cached is not null)
            return cached;

        var value = await factory();
        cache.Set(key, value, CacheTtl);
        return value;
    }
}
