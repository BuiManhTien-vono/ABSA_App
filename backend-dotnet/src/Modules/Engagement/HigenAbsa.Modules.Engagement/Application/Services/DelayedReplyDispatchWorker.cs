using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Jobs;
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
            var marketplaceReply = tenantScope.ServiceProvider.GetService<IMarketplaceReplyContract>();
            var ids = group.Select(x => x.Id).ToList();

            var responses = await db.ReviewResponses
                .Where(r => ids.Contains(r.Id) && r.Status == "QUEUED")
                .ToListAsync(ct);

            if (responses.Count == 0)
                continue;

            var sentReviewIds = new List<Guid>();
            foreach (var resp in responses)
            {
                await DispatchResponseEntityAsync(resp, marketplaceReply, nowUtc, ct);
                if (resp.Status == "SENT")
                    sentReviewIds.Add(resp.ReviewId);
            }

            await db.SaveChangesAsync(ct);
            if (reviewLookup != null)
            {
                foreach (var reviewId in sentReviewIds)
                {
                    await reviewLookup.MarkReviewRepliedAsync(reviewId, ct);
                }
            }
            totalDispatched += sentReviewIds.Count;
        }

        if (totalDispatched > 0)
        {
            logger.LogInformation("Dispatched {Count} delayed QUEUED review responses across tenants.", totalDispatched);
        }

        return totalDispatched;
    }

    internal static async Task<bool> DispatchResponseEntityAsync(
        ReviewResponse resp,
        IMarketplaceReplyContract? marketplaceReply,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (marketplaceReply != null)
        {
            var push = await marketplaceReply.PushReplyAsync(resp.ReviewId, resp.ResponseText, ct);
            resp.PlatformResponseId = push.PlatformResponseId;
            if (!push.Success)
            {
                resp.Status = "FAILED";
                resp.ErrorMessage = push.ErrorMessage;
                resp.UpdatedAt = nowUtc;
                return false;
            }
        }

        resp.Status = "SENT";
        resp.ErrorMessage = null;
        resp.UpdatedAt = nowUtc;
        return true;
    }
}

/// <summary>
/// P1-BE-02 Job 1: Cầu nối Quartz.NET bền vững cho Delayed Auto-Reply
/// (cả quét bù định kỳ qua IBackgroundJob lẫn trigger đích danh qua IDelayedReplyDispatcher).
/// </summary>
public sealed class DelayedReplyDispatchJob(
    IServiceScopeFactory scopeFactory,
    ILogger<DelayedReplyDispatchWorker> logger) : IBackgroundJob, IDelayedReplyDispatcher
{
    public string Name => BackgroundJobNames.DelayedReplyDispatch;

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        using var helper = new DelayedReplyDispatchWorker(scopeFactory, logger);
        return await helper.DispatchDueRepliesAsync(DateTimeOffset.UtcNow, cancellationToken);
    }

    public async Task<bool> DispatchAsync(Guid tenantId, Guid responseId, CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        using var _ = AmbientTenantContext.Use(tenantId);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EngagementDbContext>();
        var reviewLookup = scope.ServiceProvider.GetService<IReviewLookupContract>();
        var marketplaceReply = scope.ServiceProvider.GetService<IMarketplaceReplyContract>();

        var resp = await db.ReviewResponses
            .FirstOrDefaultAsync(r => r.Id == responseId && r.Status == "QUEUED", cancellationToken);
        if (resp == null) return false;

        var ok = await DelayedReplyDispatchWorker.DispatchResponseEntityAsync(resp, marketplaceReply, nowUtc, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        if (ok && reviewLookup != null)
        {
            await reviewLookup.MarkReviewRepliedAsync(resp.ReviewId, cancellationToken);
        }

        return ok;
    }
}

