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
public class ReportsController(
    IDashboardService dashboardService,
    IBiReportExportService? exportService = null) : ControllerBase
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

    /// <summary>
    /// P2-RPT-02: Xuất báo cáo Quản trị BI định dạng Excel (.xlsx 4 sheet) hoặc PDF Executive Summary.
    /// </summary>
    [HttpGet("export")]
    [Authorize(Roles = "ADMIN,STORE_MANAGER,MANAGER,SUPER_ADMIN")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExportReport(
        [FromQuery] string format = "xlsx",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] Guid? storeId = null,
        CancellationToken ct = default)
    {
        if (exportService == null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { detail = "BI Export service is unavailable." });

        try
        {
            var file = await exportService.ExportAsync(format, from, to, storeId, ct);
            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
    }
}
