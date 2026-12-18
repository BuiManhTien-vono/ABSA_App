using HigenAbsa.Modules.Reporting.Application.DTOs;

namespace HigenAbsa.Modules.Reporting.Application.Services;

public interface IDashboardService
{
    Task<DashboardKpiDto> GetKpiAsync(DateTime? dateFrom, DateTime? dateTo, Guid? storeId = null, string? platformCode = null);
    Task<List<SentimentTrendDto>> GetSentimentTrendAsync(DateTime? dateFrom, DateTime? dateTo, string groupBy, Guid? storeId = null, string? platformCode = null);
    Task<List<PlatformDistributionDto>> GetPlatformDistributionAsync(DateTime? dateFrom, DateTime? dateTo, Guid? storeId = null, string? platformCode = null);
    Task<List<NegativeSpikeDto>> GetNegativeSpikesAsync(int days, Guid? storeId = null, string? platformCode = null);
    Task<List<RecentReviewDto>> GetRecentReviewsAsync(int count, Guid? storeId = null, string? platformCode = null, DateTime? dateFrom = null, DateTime? dateTo = null);
    Task<List<AspectSummaryDto>> GetAspectSummaryAsync(
        Guid? storeId = null,
        int? maxItems = 15,
        DateTime? dateFrom = null,
        DateTime? dateTo = null,
        string? platformCode = null);
    Task<List<KeywordAnalyticsDto>> GetKeywordAnalyticsAsync(
        Guid? storeId = null,
        string? platformCode = null,
        DateTime? from = null,
        DateTime? to = null,
        string? sentiment = null,
        int top = 30);
}

