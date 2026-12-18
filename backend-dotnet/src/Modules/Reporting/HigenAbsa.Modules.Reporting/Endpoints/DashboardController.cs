using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Application.Services;

namespace HigenAbsa.Modules.Reporting.Endpoints;

[ApiController]
[Route("api/v1/dashboard")]
[Authorize]
[OutputCache(PolicyName = "DashboardCache")]
public class DashboardController(IDashboardService dashboardService) : ControllerBase
{
    [HttpGet("kpi")]
    [ProducesResponseType(typeof(DashboardKpiDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetKpi(
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null)
    {
        var kpi = await dashboardService.GetKpiAsync(dateFrom, dateTo, storeId, platformCode);
        return Ok(kpi);
    }

    [HttpGet("sentiment-trend")]
    [ProducesResponseType(typeof(List<SentimentTrendDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSentimentTrend(
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] string groupBy = "day",
        [FromQuery] Guid? storeId = null,
        [FromQuery] int? days = null,
        [FromQuery] string? platformCode = null)
    {
        var effectiveFrom = dateFrom ?? (days.HasValue ? DateTime.UtcNow.AddDays(-Math.Clamp(days.Value, 1, 365)) : null);
        var trend = await dashboardService.GetSentimentTrendAsync(effectiveFrom, dateTo, groupBy, storeId, platformCode);
        return Ok(trend);
    }

    [HttpGet("platform-distribution")]
    [ProducesResponseType(typeof(List<PlatformDistributionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPlatformDistribution(
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null)
    {
        var distribution = await dashboardService.GetPlatformDistributionAsync(dateFrom, dateTo, storeId, platformCode);
        return Ok(distribution);
    }

    [HttpGet("negative-spikes")]
    [ProducesResponseType(typeof(List<NegativeSpikeDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNegativeSpikes(
        [FromQuery] int days = 7,
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null)
    {
        var spikes = await dashboardService.GetNegativeSpikesAsync(days, storeId, platformCode);
        return Ok(spikes);
    }

    [HttpGet("recent-reviews")]
    [ProducesResponseType(typeof(List<RecentReviewDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRecentReviews(
        [FromQuery] int count = 10,
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null,
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null)
    {
        var reviews = await dashboardService.GetRecentReviewsAsync(count, storeId, platformCode, dateFrom, dateTo);
        return Ok(reviews);
    }

    [HttpGet("aspect-summary")]
    [ProducesResponseType(typeof(List<AspectSummaryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAspectSummary(
        [FromQuery] Guid? storeId = null,
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] string? platformCode = null)
    {
        var aspects = await dashboardService.GetAspectSummaryAsync(storeId, 15, dateFrom, dateTo, platformCode);
        return Ok(aspects);
    }
}

