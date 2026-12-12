using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Reporting.Application.Services;

/// <summary>
/// P2-RPT-02: Lập lịch tự động tổng hợp và gửi báo cáo BI tuần qua Email (đa Tenant, hỗ trợ cấu hình DayOfWeek, UTC+7).
/// </summary>
public sealed class WeeklyDigestSchedulerWorker(
    IServiceScopeFactory scopeFactory,
    WeeklyDigestOptions options,
    ILogger<WeeklyDigestSchedulerWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            logger.LogInformation("WeeklyDigestSchedulerWorker is disabled via configuration.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var nextRunUtc = ComputeNextRunUtc(nowUtc);
            var delay = nextRunUtc - nowUtc;
            if (delay > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(delay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }

            try
            {
                await SendWeeklyDigestAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "WeeklyDigestSchedulerWorker failed sending weekly BI digest.");
            }
        }
    }

    public DateTimeOffset ComputeNextRunUtc(DateTimeOffset nowUtc)
    {
        var vnOffset = TimeSpan.FromHours(7);
        var nowVn = nowUtc.ToOffset(vnOffset);
        var targetDay = Enum.TryParse<DayOfWeek>(options.DayOfWeek, ignoreCase: true, out var parsed)
            ? parsed
            : DayOfWeek.Monday;
        int daysUntilTarget = ((int)targetDay - (int)nowVn.DayOfWeek + 7) % 7;
        var candidate = new DateTimeOffset(
            nowVn.Year, nowVn.Month, nowVn.Day,
            Math.Clamp(options.Hour, 0, 23),
            Math.Clamp(options.Minute, 0, 59),
            0, vnOffset).AddDays(daysUntilTarget);

        if (candidate <= nowVn)
            candidate = candidate.AddDays(7);

        return candidate.ToUniversalTime();
    }

    public async Task<int> SendWeeklyDigestAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        IReadOnlyList<Guid> activeTenantIds;
        using (var dirScope = scopeFactory.CreateScope())
        {
            var directory = dirScope.ServiceProvider.GetService<ITenantDirectoryContract>();
            activeTenantIds = directory != null
                ? await directory.GetActiveTenantIdsAsync(ct)
                : [TenantConstants.DefaultTenantId];
        }

        var configuredRecipients = options.RecipientEmails
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .ToList();

        var fromDate = nowUtc.UtcDateTime.AddDays(-7);
        var toDate = nowUtc.UtcDateTime;
        int totalSent = 0;

        foreach (var tenantId in activeTenantIds.Distinct())
        {
            using var tenantCtx = AmbientTenantContext.Use(tenantId);
            using var scope = scopeFactory.CreateScope();
            var exportService = scope.ServiceProvider.GetRequiredService<IBiReportExportService>();
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            var userLookup = scope.ServiceProvider.GetService<IUserLookupContract>();
            var tenantSettings = scope.ServiceProvider.GetService<ITenantSettingsContract>();

            var tenantCfg = tenantSettings != null
                ? await tenantSettings.GetWeeklyDigestConfigAsync(tenantId, ct)
                : null;
            if (tenantCfg?.Enabled == false)
                continue;

            var tenantRecipients = tenantCfg?.RecipientEmails is { Count: > 0 }
                ? tenantCfg.RecipientEmails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim())
                : configuredRecipients;
            var recipients = new HashSet<string>(tenantRecipients, StringComparer.OrdinalIgnoreCase);
            if (userLookup != null)
            {
                var subscribers = await userLookup.GetActiveUsersByRolesAsync(["ADMIN", "STORE_MANAGER", "MANAGER"], ct);
                foreach (var u in subscribers)
                {
                    if (!string.IsNullOrWhiteSpace(u.Email))
                        recipients.Add(u.Email.Trim());
                }
            }

            if (recipients.Count == 0)
                continue;

            var xlsx = await exportService.ExportAsync("xlsx", fromDate, toDate, null, ct);
            var pdf = await exportService.ExportAsync("pdf", fromDate, toDate, null, ct);

            var subject = $"[HIGEN-ABSA] Báo cáo Quản trị BI Tuần ({fromDate:dd/MM} - {toDate:dd/MM/yyyy})";
            var body = $@"
<h3>Báo cáo Quản trị BI Định kỳ Hàng tuần — HIGEN-ABSA</h3>
<p>Kính gửi anh/chị,</p>
<p>Hệ thống tự động tổng hợp dữ liệu đánh giá khách hàng và hiệu suất CSKH trong 7 ngày qua ({fromDate:dd/MM/yyyy} – {toDate:dd/MM/yyyy}).</p>
<p>Vui lòng xem chi tiết trong 2 tệp đính kèm (.xlsx và .pdf).</p>";

            await emailSender.SendAsync(
                recipients.ToList(),
                subject,
                body,
                [
                    new EmailAttachment(xlsx.FileName, xlsx.ContentType, xlsx.Content),
                    new EmailAttachment(pdf.FileName, pdf.ContentType, pdf.Content)
                ],
                ct);

            totalSent += recipients.Count;
        }

        return totalSent;
    }
}
