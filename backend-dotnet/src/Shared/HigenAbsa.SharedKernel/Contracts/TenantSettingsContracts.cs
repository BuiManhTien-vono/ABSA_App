namespace HigenAbsa.SharedKernel.Contracts;

/// <summary>Cấu hình cảnh báo theo từng Tenant (fallback về appsettings.json nếu null).</summary>
public sealed record TenantAlertingConfigDto(
    int? NegativeSpikeThreshold,
    int? NegativeSpikeWindowMinutes,
    string? TelegramBotToken,
    string? TelegramChatId,
    string? WebhookUrl);

/// <summary>Cấu hình báo cáo BI tuần theo từng Tenant.</summary>
public sealed record TenantWeeklyDigestConfigDto(
    bool? Enabled,
    string? DayOfWeek,
    int? Hour,
    int? Minute,
    IReadOnlyList<string>? RecipientEmails);

public interface ITenantSettingsContract
{
    Task<TenantAlertingConfigDto?> GetAlertingConfigAsync(Guid tenantId, CancellationToken ct = default);
    Task<TenantWeeklyDigestConfigDto?> GetWeeklyDigestConfigAsync(Guid tenantId, CancellationToken ct = default);
}
