using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// Worker định kỳ kiểm tra các ReviewResponse đang ở trạng thái QUEUED đã đến hạn SentAt
/// và chuyển sang SENT để đẩy phản hồi tự động theo lịch DelayMinutes (hỗ trợ đa Tenant).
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
        List<(Guid Id, Guid TenantId)> dueTargets;
        using (var probeScope = scopeFactory.CreateScope())
        {
            var probeDb = probeScope.ServiceProvider.GetRequiredService<EngagementDbContext>();
            dueTargets = await probeDb.ReviewResponses
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => r.Status == "QUEUED" && r.SentAt <= nowUtc)
                .Select(r => new ValueTuple<Guid, Guid>(r.Id, r.TenantId))
                .ToListAsync(ct);
        }

        if (dueTargets.Count == 0)
            return 0;

        int totalDispatched = 0;
        foreach (var group in dueTargets.GroupBy(x => x.TenantId))
        {
            using var tenantCtx = AmbientTenantContext.Use(group.Key);
            using var tenantScope = scopeFactory.CreateScope();
            var db = tenantScope.ServiceProvider.GetRequiredService<EngagementDbContext>();
            var reviewLookup = tenantScope.ServiceProvider.GetService<IReviewLookupContract>();
            var ids = group.Select(x => x.Id).ToList();

            var responses = await db.ReviewResponses
                .Where(r => ids.Contains(r.Id) && r.Status == "QUEUED")
                .ToListAsync(ct);

            if (responses.Count == 0)
                continue;

            foreach (var resp in responses)
            {
                resp.Status = "SENT";
                resp.UpdatedAt = nowUtc;
            }

            await db.SaveChangesAsync(ct);
            if (reviewLookup != null)
            {
                foreach (var resp in responses)
                {
                    await reviewLookup.MarkReviewRepliedAsync(resp.ReviewId, ct);
                }
            }
            totalDispatched += responses.Count;
        }

        if (totalDispatched > 0)
        {
            logger.LogInformation("Dispatched {Count} delayed QUEUED review responses across tenants.", totalDispatched);
        }

        return totalDispatched;
    }
}

