using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Application.Services;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HigenAbsa.WebApi.Endpoints;

/// <summary>
/// REQ-SYS-03: Kiểm thử cấu hình Webhook/Telegram và Weekly Digest theo Tenant tại Host
/// (để Engagement và Reporting tiếp tục cô lập 100%).
/// </summary>
[ApiController]
[Route("api/v1/settings")]
[Authorize(Roles = "ADMIN,SUPER_ADMIN")]
public sealed class TenantSettingsTestController(
    IExternalAlertClient alertClient,
    IBiReportExportService exportService,
    IEmailSender emailSender,
    ITenantSettingsContract tenantSettings,
    ITenantProvider tenantProvider,
    WeeklyDigestOptions digestOptions,
    IUserLookupContract userLookup) : ControllerBase
{
    [HttpPost("test-webhook")]
    public async Task<IActionResult> TestWebhook(CancellationToken ct = default)
    {
        var sample = new NotificationDto
        {
            Id = Guid.NewGuid(),
            Type = "NEGATIVE_SPIKE",
            Severity = "INFO",
            Title = "Kiểm thử kết nối Webhook/Telegram HIGEN-ABSA",
            Message = $"Cảnh báo kiểm thử được kích hoạt cho Tenant {tenantProvider.CurrentTenantId}.",
            ReferenceType = "TENANT_SETTINGS_TEST",
            CreatedAt = DateTimeOffset.UtcNow
        };
        await alertClient.SendAlertAsync(sample, ct);
        return Ok(new { sent = true, timestamp = DateTimeOffset.UtcNow });
    }

    [HttpPost("test-weekly-digest")]
    public async Task<IActionResult> TestWeeklyDigest(CancellationToken ct = default)
    {
        var cfg = await tenantSettings.GetWeeklyDigestConfigAsync(tenantProvider.CurrentTenantId, ct);
        var recipients = new HashSet<string>(
            (cfg?.RecipientEmails ?? digestOptions.RecipientEmails)
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (recipients.Count == 0)
        {
            var admins = await userLookup.GetActiveUsersByRolesAsync(["ADMIN", "STORE_MANAGER"], ct);
            foreach (var u in admins)
            {
                if (!string.IsNullOrWhiteSpace(u.Email)) recipients.Add(u.Email.Trim());
            }
        }

        if (recipients.Count == 0)
            return BadRequest(new { detail = "Chưa có email người nhận để gửi báo cáo thử nghiệm." });

        var toDate = DateTime.UtcNow;
        var fromDate = toDate.AddDays(-7);
        var xlsx = await exportService.ExportAsync("xlsx", fromDate, toDate, null, ct);
        var pdf = await exportService.ExportAsync("pdf", fromDate, toDate, null, ct);

        await emailSender.SendAsync(
            recipients,
            $"[HIGEN-ABSA] Báo cáo BI Tuần (Kiểm thử {fromDate:dd/MM} - {toDate:dd/MM/yyyy})",
            "<p>Đây là email kiểm thử báo cáo Quản trị BI Tuần từ trang Cài đặt Tenant HIGEN-ABSA.</p>",
            [
                new EmailAttachment(xlsx.FileName, xlsx.ContentType, xlsx.Content),
                new EmailAttachment(pdf.FileName, pdf.ContentType, pdf.Content)
            ],
            ct);

        return Ok(new { sent = true, recipient_count = recipients.Count });
    }
}
