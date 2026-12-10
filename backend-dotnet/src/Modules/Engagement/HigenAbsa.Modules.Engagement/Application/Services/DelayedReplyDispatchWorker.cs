using HigenAbsa.Modules.Engagement.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// Worker định kỳ kiểm tra các ReviewResponse đang ở trạng thái QUEUED đã đến hạn SentAt
/// và chuyển sang SENT để đẩy phản hồi tự động theo lịch DelayMinutes.
/// </summary>
public sealed class DelayedReplyDispatchWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<DelayedReplyDispatchWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchDueRepliesAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error dispatching delayed QUEUED review responses.");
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

    public async Task<int> DispatchDueRepliesAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EngagementDbContext>();

        var dueResponses = await db.ReviewResponses
            .Where(r => r.Status == "QUEUED" && r.SentAt <= nowUtc)
            .ToListAsync(ct);

        if (dueResponses.Count == 0)
            return 0;

        foreach (var resp in dueResponses)
        {
            resp.Status = "SENT";
            resp.UpdatedAt = nowUtc;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Dispatched {Count} delayed QUEUED review responses.", dueResponses.Count);
        return dueResponses.Count;
    }
}

