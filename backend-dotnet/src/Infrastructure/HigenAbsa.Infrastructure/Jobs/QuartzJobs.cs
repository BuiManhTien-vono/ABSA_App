using HigenAbsa.SharedKernel.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace HigenAbsa.Infrastructure.Jobs;

public static class QuartzKeys
{
    public const string RecurringGroup = "higen-recurring";
    public const string DelayedReplyGroup = "higen-delayed-reply";

    public static JobKey Recurring(string name) => new(name, RecurringGroup);
}

/// <summary>
/// Cầu nối Quartz -> IBackgroundJob (do các Module hiện thực). Mỗi lần chạy tạo một DI scope riêng.
/// DisallowConcurrentExecution: không bao giờ chạy chồng 2 lượt cùng 1 job (kể cả khi chạy nhiều instance cluster).
/// </summary>
[DisallowConcurrentExecution]
public sealed class NamedBackgroundQuartzJob(
    IServiceScopeFactory scopeFactory,
    ILogger<NamedBackgroundQuartzJob> logger) : IJob
{
    public const string NameKey = "name";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var name = context.MergedJobDataMap.GetString(NameKey) ?? context.JobDetail.Key.Name;
        using var scope = scopeFactory.CreateScope();
        var job = scope.ServiceProvider.GetServices<IBackgroundJob>()
            .FirstOrDefault(j => string.Equals(j.Name, name, StringComparison.Ordinal));

        if (job == null)
        {
            logger.LogWarning("Không tìm thấy IBackgroundJob '{Job}' trong DI (Module chưa được nạp ở host này).", name);
            return;
        }

        try
        {
            var processed = await job.RunAsync(cancellationToken);
            logger.LogInformation("Job '{Job}' hoàn tất: {Count} bản ghi.", name, processed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Không ném lại để Quartz không refire dồn dập; lượt định kỳ kế tiếp sẽ thử lại.
            logger.LogError(ex, "Job '{Job}' thất bại.", name);
        }
    }
}

/// <summary>Trigger một lần bền vững: gửi 1 phản hồi QUEUED đúng thời điểm SentAt.</summary>
public sealed class DelayedReplyQuartzJob(
    IServiceScopeFactory scopeFactory,
    ILogger<DelayedReplyQuartzJob> logger) : IJob
{
    public const string TenantIdKey = "tenantId";
    public const string ResponseIdKey = "responseId";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var map = context.MergedJobDataMap;
        if (!Guid.TryParse(map.GetString(TenantIdKey), out var tenantId) ||
            !Guid.TryParse(map.GetString(ResponseIdKey), out var responseId))
        {
            logger.LogWarning("DelayedReplyQuartzJob thiếu tenantId/responseId hợp lệ.");
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var dispatcher = scope.ServiceProvider.GetService<IDelayedReplyDispatcher>();
        if (dispatcher == null)
        {
            logger.LogWarning("Host không có IDelayedReplyDispatcher; bỏ qua phản hồi {ResponseId}.", responseId);
            return;
        }

        try
        {
            var sent = await dispatcher.DispatchAsync(tenantId, responseId, cancellationToken);
            logger.LogInformation("Delayed reply {ResponseId} (tenant {TenantId}) dispatched={Sent}.", responseId, tenantId, sent);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Job quét bù (delayed-reply-dispatch) sẽ nhặt lại phản hồi QUEUED này.
            logger.LogError(ex, "Delayed reply {ResponseId} dispatch thất bại.", responseId);
        }
    }
}

public sealed class QuartzDelayedReplyScheduler(ISchedulerFactory schedulerFactory) : IDelayedReplyScheduler
{
    public async Task ScheduleAsync(
        Guid tenantId, Guid responseId, DateTimeOffset runAtUtc, CancellationToken cancellationToken = default)
    {
        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        var id = $"reply-{responseId:N}";

        var job = JobBuilder.Create<DelayedReplyQuartzJob>()
            .WithIdentity(id, QuartzKeys.DelayedReplyGroup)
            .UsingJobData(DelayedReplyQuartzJob.TenantIdKey, tenantId.ToString())
            .UsingJobData(DelayedReplyQuartzJob.ResponseIdKey, responseId.ToString())
            .RequestRecovery()
            .Build();

        var trigger = TriggerBuilder.Create()
            .WithIdentity(id, QuartzKeys.DelayedReplyGroup)
            .StartAt(runAtUtc)
            .WithSimpleSchedule(s => s.WithMisfireInstruction(SimpleTriggerMisfireInstruction.FireNow))
            .Build();

        await scheduler.ScheduleJob(job, trigger, new ScheduleJobOptions { Replace = true }, cancellationToken);
    }
}

public sealed class QuartzBackgroundJobTrigger(ISchedulerFactory schedulerFactory) : IBackgroundJobTrigger
{
    public IReadOnlyCollection<string> JobNames => BackgroundJobNames.All;

    public async Task<bool> TriggerAsync(string jobName, CancellationToken cancellationToken = default)
    {
        if (!BackgroundJobNames.All.Contains(jobName, StringComparer.Ordinal)) return false;

        var scheduler = await schedulerFactory.GetScheduler(cancellationToken);
        var key = QuartzKeys.Recurring(jobName);
        if (!await scheduler.Exists(key, cancellationToken)) return false;

        await scheduler.TriggerJob(key, cancellationToken);
        return true;
    }
}

