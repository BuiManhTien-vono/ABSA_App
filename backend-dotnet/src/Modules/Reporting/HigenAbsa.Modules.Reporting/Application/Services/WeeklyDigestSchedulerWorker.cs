using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.SharedKernel.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Reporting.Application.Services;

/// <summary>
/// P2-RPT-02: Lập lịch tự động tổng hợp và gửi báo cáo BI tuần qua Email vào 08:00 sáng Thứ 2 (UTC+7).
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
        int daysUntilMonday = ((int)DayOfWeek.Monday - (int)nowVn.DayOfWeek + 7) % 7;
        var candidate = new DateTimeOffset(
            nowVn.Year, nowVn.Month, nowVn.Day,
            Math.Clamp(options.Hour, 0, 23),
            Math.Clamp(options.Minute, 0, 59),
            0, vnOffset).AddDays(daysUntilMonday);

        if (candidate <= nowVn)
            candidate = candidate.AddDays(7);

        return candidate.ToUniversalTime();
    }

    public async Task<int> SendWeeklyDigestAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var exportService = scope.ServiceProvider.GetRequiredService<IBiReportExportService>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var userLookup = scope.ServiceProvider.GetService<IUserLookupContract>();

        var recipients = options.RecipientEmails
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (recipients.Count == 0 && userLookup != null)
        {
            var subscribers = await userLookup.GetActiveUsersByRolesAsync(["ADMIN", "STORE_MANAGER", "MANAGER"], ct);
            recipients = subscribers.Select(u => u.Email).Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList();
        }

        if (recipients.Count == 0)
            return 0;

        var fromDate = nowUtc.UtcDateTime.AddDays(-7);
        var toDate = nowUtc.UtcDateTime;

        var xlsx = await exportService.ExportAsync("xlsx", fromDate, toDate, null, ct);
        var pdf = await exportService.ExportAsync("pdf", fromDate, toDate, null, ct);

        var subject = $"[HIGEN-ABSA] Báo cáo Quản trị BI Tuần ({fromDate:dd/MM} - {toDate:dd/MM/yyyy})";
        var body = $@"
<h3>Báo cáo Quản trị BI Định kỳ Hàng tuần — HIGEN-ABSA</h3>
<p>Kính gửi anh/chị,</p>
<p>Hệ thống tự động tổng hợp dữ liệu đánh giá khách hàng và hiệu suất CSKH trong 7 ngày qua ({fromDate:dd/MM/yyyy} – {toDate:dd/MM/yyyy}).</p>
<p>Vui lòng xem chi tiết trong 2 tệp đính kèm (.xlsx và .pdf).</p>";

        await emailSender.SendAsync(
            recipients,
            subject,
            body,
            [
                new EmailAttachment(xlsx.FileName, xlsx.ContentType, xlsx.Content),
                new EmailAttachment(pdf.FileName, pdf.ContentType, pdf.Content)
            ],
            ct);

        return recipients.Count;
    }
}
