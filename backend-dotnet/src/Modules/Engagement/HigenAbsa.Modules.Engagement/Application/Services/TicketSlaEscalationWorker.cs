using HigenAbsa.Modules.Engagement.Application.DTOs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// P2-ENG-03: Worker quét định kỳ (mặc định mỗi 60 giây) các Ticket đang OPEN hoặc IN_PROGRESS
/// quá hạn DueAt để đánh dấu IsSlaBreached = true, nâng Priority 1 bậc và phát cảnh báo CRITICAL SLA_BREACHED.
/// </summary>
public sealed class TicketSlaEscalationWorker(
    IServiceScopeFactory scopeFactory,
    AlertingOptions options,
    ILogger<TicketSlaEscalationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(options.SlaScanIntervalSeconds, 10, 3600));
        using var timer = new PeriodicTimer(interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var ticketService = scope.ServiceProvider.GetRequiredService<ITicketService>();
                var escalated = await ticketService.EscalateOverdueTicketsAsync(DateTimeOffset.UtcNow, stoppingToken);
                if (escalated > 0)
                {
                    logger.LogWarning("TicketSlaEscalationWorker escalated {Count} overdue tickets.", escalated);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error running TicketSlaEscalationWorker scan.");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}

