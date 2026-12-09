using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace HigenAbsa.Modules.Reporting.Endpoints;

[ApiController]
[Route("api/v1/reports")]
[Authorize]
public class ReportsController(IDashboardService dashboardService) : ControllerBase
{
    /// <summary>
    /// P2-RPT-01: Thống kê đám mây từ khóa / top vấn đề nổi cộm (Word Cloud Analytics) với OutputCache 30s.
    /// </summary>
    [HttpGet("keywords")]
    [OutputCache(PolicyName = "DashboardCache")]
    [ProducesResponseType(typeof(List<KeywordAnalyticsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetKeywords(
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? sentiment = "ALL",
        [FromQuery] int top = 30)
    {
        var keywords = await dashboardService.GetKeywordAnalyticsAsync(
            storeId, platformCode, from, to, sentiment, top);
        return Ok(keywords);
    }
}
