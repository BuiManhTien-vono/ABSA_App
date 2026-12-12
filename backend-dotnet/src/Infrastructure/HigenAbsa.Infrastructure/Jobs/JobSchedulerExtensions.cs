using HigenAbsa.SharedKernel.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;

namespace HigenAbsa.Infrastructure.Jobs;

public static class JobSchedulerExtensions
{
    /// <summary>
    /// P1-BE-02: Đăng ký Quartz.NET với SQL Server AdoJobStore (bền vững, cluster-safe) + 4 job định kỳ:
    /// delayed-reply-dispatch, store-sync, oauth-token-refresh, refresh-token-cleanup.
    /// Chỉ gọi ở host WebApi (InferenceWorker không lập lịch).
    /// </summary>
    public static IServiceCollection AddPersistentJobScheduler(
        this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(JobSchedulerOptions.SectionName).Get<JobSchedulerOptions>()
            ?? new JobSchedulerOptions();
        services.AddSingleton(options);

        services.AddSingleton<IDelayedReplyScheduler, QuartzDelayedReplyScheduler>();
        services.AddSingleton<IBackgroundJobTrigger, QuartzBackgroundJobTrigger>();

        if (!options.Enabled) return services;

        var connectionString = configuration.GetConnectionString("DefaultConnection") ?? "";
        var usePersistent = options.UsePersistentStore && !string.IsNullOrWhiteSpace(connectionString);
        var initialDelay = TimeSpan.FromSeconds(Math.Max(1, options.InitialDelaySeconds));

        services.AddQuartz(q =>
        {
            q.ConfigureScheduler(s =>
            {
                s.InstanceName = options.SchedulerName;
                s.InstanceId = "AUTO";
            });
            q.UseSimpleTypeLoader();
            q.UseDefaultThreadPool(Math.Max(2, options.ThreadCount));

            if (usePersistent)
            {
                q.UsePersistentStore(store =>
                {
                    store.ConfigureStore(o => o.StoreJobDataAsStrings = true);
                    store.UseSqlServer(Microsoft.Data.SqlClient.SqlClientFactory.Instance, connectionString);
                    if (options.Clustered) store.UseClustering(_ => { });
                });
            }

            void AddInterval(string name, int seconds)
            {
                var key = QuartzKeys.Recurring(name);
                q.AddJob<NamedBackgroundQuartzJob>(j => j
                    .WithIdentity(key)
                    .UsingJobData(NamedBackgroundQuartzJob.NameKey, name)
                    .StoreDurably());
                q.AddTrigger(t => t
                    .ForJob(key)
                    .WithIdentity($"{name}-trigger", QuartzKeys.RecurringGroup)
                    .StartAt(DateTimeOffset.UtcNow.Add(initialDelay))
                    .WithSimpleSchedule(s => s
                        .WithInterval(TimeSpan.FromSeconds(Math.Max(5, seconds)))
                        .RepeatForever()
                        .WithMisfireInstruction(SimpleTriggerMisfireInstruction.NextWithRemainingCount)));
            }

            AddInterval(BackgroundJobNames.DelayedReplyDispatch, options.DelayedReplyPollSeconds);
            AddInterval(BackgroundJobNames.StoreSync, options.StoreSyncIntervalSeconds);
            AddInterval(BackgroundJobNames.OAuthTokenRefresh, options.OAuthRefreshIntervalSeconds);

            var cleanupKey = QuartzKeys.Recurring(BackgroundJobNames.RefreshTokenCleanup);
            q.AddJob<NamedBackgroundQuartzJob>(j => j
                .WithIdentity(cleanupKey)
                .UsingJobData(NamedBackgroundQuartzJob.NameKey, BackgroundJobNames.RefreshTokenCleanup)
                .StoreDurably());
            q.AddTrigger(t => t
                .ForJob(cleanupKey)
                .WithIdentity($"{BackgroundJobNames.RefreshTokenCleanup}-trigger", QuartzKeys.RecurringGroup)
                .WithCronSchedule(options.RefreshTokenCleanupCron, c => c
                    .InTimeZone(TimeZoneInfo.Utc)
                    .WithMisfireInstruction(CronTriggerMisfireInstruction.DoNothing)));
        });

        services.AddQuartzHostedService(o => o.WaitForJobsToComplete = true);
        return services;
    }
}

