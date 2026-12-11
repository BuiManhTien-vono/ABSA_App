namespace HigenAbsa.SharedKernel.Jobs;

/// <summary>Tên chuẩn của các Background Job bền vững (P1-BE-02).</summary>
public static class BackgroundJobNames
{
    public const string DelayedReplyDispatch = "delayed-reply-dispatch";
    public const string StoreSync = "store-sync";
    public const string OAuthTokenRefresh = "oauth-token-refresh";
    public const string RefreshTokenCleanup = "refresh-token-cleanup";

    public static readonly IReadOnlyList<string> All =
    [
        DelayedReplyDispatch, StoreSync, OAuthTokenRefresh, RefreshTokenCleanup,
    ];
}

/// <summary>
/// Một công việc nền do Module sở hữu. Infrastructure (Quartz.NET + SQL Server AdoJobStore) chịu trách nhiệm
/// lập lịch bền vững và gọi <see cref="RunAsync"/> — Module không phụ thuộc vào thư viện lập lịch.
/// </summary>
public interface IBackgroundJob
{
    string Name { get; }

    /// <summary>Thực thi job; trả về số bản ghi đã xử lý (để log / kiểm thử).</summary>
    Task<int> RunAsync(CancellationToken cancellationToken = default);
}

/// <summary>Cho phép kích hoạt thủ công 1 job theo tên (Admin / E2E / kiểm thử).</summary>
public interface IBackgroundJobTrigger
{
    IReadOnlyCollection<string> JobNames { get; }
    Task<bool> TriggerAsync(string jobName, CancellationToken cancellationToken = default);
}

/// <summary>
/// Lập lịch bền vững (lưu trong SQL Server) cho 1 phản hồi QUEUED sẽ được gửi vào đúng thời điểm
/// <c>runAtUtc</c> — sống sót qua việc khởi động lại Backend (TC-BE02-01).
/// </summary>
public interface IDelayedReplyScheduler
{
    Task ScheduleAsync(Guid tenantId, Guid responseId, DateTimeOffset runAtUtc, CancellationToken cancellationToken = default);
}

/// <summary>Do Engagement hiện thực: gửi 1 phản hồi QUEUED đã đến hạn (idempotent).</summary>
public interface IDelayedReplyDispatcher
{
    Task<bool> DispatchAsync(Guid tenantId, Guid responseId, CancellationToken cancellationToken = default);
}

