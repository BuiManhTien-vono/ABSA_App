namespace HigenAbsa.Infrastructure.Jobs;

/// <summary>Cấu hình Persistent Job Scheduler (Quartz.NET + SQL Server AdoJobStore) — section "Jobs".</summary>
public sealed class JobSchedulerOptions
{
    public const string SectionName = "Jobs";

    /// <summary>Bật/tắt hoàn toàn Scheduler (vd. host không cần lập lịch).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>true = lưu job/trigger vào SQL Server (QRTZ_*). false = RAMJobStore (unit test / dev không SQL).</summary>
    public bool UsePersistentStore { get; set; } = true;

    public bool Clustered { get; set; } = true;

    public string SchedulerName { get; set; } = "HigenAbsaScheduler";

    public int ThreadCount { get; set; } = 4;

    /// <summary>Độ trễ trước lần chạy đầu tiên của các job định kỳ sau khi khởi động.</summary>
    public int InitialDelaySeconds { get; set; } = 20;

    /// <summary>Quét bù các phản hồi QUEUED đã đến hạn (phòng khi trigger bị mất).</summary>
    public int DelayedReplyPollSeconds { get; set; } = 30;

    /// <summary>Chu kỳ đồng bộ gian hàng — mặc định 30 phút (1800s); đặt 60–120s khi kiểm thử.</summary>
    public int StoreSyncIntervalSeconds { get; set; } = 1800;

    /// <summary>Chu kỳ quét gia hạn OAuth token — mặc định mỗi giờ.</summary>
    public int OAuthRefreshIntervalSeconds { get; set; } = 3600;

    /// <summary>Cron dọn RefreshToken hết hạn &gt; 30 ngày — mặc định 02:00 UTC hằng ngày.</summary>
    public string RefreshTokenCleanupCron { get; set; } = "0 0 2 * * ?";
}

