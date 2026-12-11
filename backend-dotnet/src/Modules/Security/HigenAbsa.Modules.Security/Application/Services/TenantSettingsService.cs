using System.Text.Json;
using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Domain;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Security.Application.Services;

public interface ITenantSettingsService
{
    Task<TenantSettingsViewDto> GetForTenantAsync(Guid tenantId, CancellationToken ct = default);
    Task<TenantSettingsViewDto> UpsertForTenantAsync(Guid tenantId, UpdateTenantSettingsRequest request, CancellationToken ct = default);
}

public sealed class TenantSettingsService(
    SecurityDbContext db,
    ISecretProtector? secretProtector = null) : ITenantSettingsService, ITenantSettingsContract
{
    private readonly ISecretProtector _protector = secretProtector ?? PassThroughSecretProtector.Instance;

    public async Task<TenantSettingsViewDto> GetForTenantAsync(Guid tenantId, CancellationToken ct = default)
    {
        var row = await db.TenantSettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

        return row == null
            ? new TenantSettingsViewDto { TenantId = tenantId }
            : MapView(row);
    }

    public async Task<TenantSettingsViewDto> UpsertForTenantAsync(
        Guid tenantId, UpdateTenantSettingsRequest request, CancellationToken ct = default)
    {
        var row = await db.TenantSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

        if (row == null)
        {
            row = new TenantSetting
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                CreatedAt = DateTimeOffset.UtcNow
            };
            db.TenantSettings.Add(row);
        }

        if (request.NegativeSpikeThreshold.HasValue)
            row.NegativeSpikeThreshold = request.NegativeSpikeThreshold;
        if (request.NegativeSpikeWindowMinutes.HasValue)
            row.NegativeSpikeWindowMinutes = request.NegativeSpikeWindowMinutes;
        if (request.ClearTelegramBotToken)
            row.TelegramBotTokenEncrypted = null;
        else if (!string.IsNullOrWhiteSpace(request.TelegramBotToken))
            row.TelegramBotTokenEncrypted = _protector.Protect(request.TelegramBotToken.Trim());

        if (request.TelegramChatId != null)
            row.TelegramChatId = string.IsNullOrWhiteSpace(request.TelegramChatId) ? null : request.TelegramChatId.Trim();
        if (request.WebhookUrl != null)
            row.WebhookUrl = string.IsNullOrWhiteSpace(request.WebhookUrl) ? null : request.WebhookUrl.Trim();
        if (request.WeeklyDigestEnabled.HasValue)
            row.WeeklyDigestEnabled = request.WeeklyDigestEnabled;
        if (request.WeeklyDigestDayOfWeek != null)
            row.WeeklyDigestDayOfWeek = string.IsNullOrWhiteSpace(request.WeeklyDigestDayOfWeek) ? null : request.WeeklyDigestDayOfWeek.Trim();
        if (request.WeeklyDigestHour.HasValue)
            row.WeeklyDigestHour = request.WeeklyDigestHour;
        if (request.WeeklyDigestMinute.HasValue)
            row.WeeklyDigestMinute = request.WeeklyDigestMinute;
        if (request.WeeklyDigestRecipients != null)
        {
            var cleaned = request.WeeklyDigestRecipients
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            row.WeeklyDigestRecipientsJson = JsonSerializer.Serialize(cleaned);
        }

        row.MarkUpdated();
        await db.SaveChangesAsync(ct);
        return MapView(row);
    }

    public async Task<TenantAlertingConfigDto?> GetAlertingConfigAsync(Guid tenantId, CancellationToken ct = default)
    {
        var row = await db.TenantSettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (row == null) return null;

        return new TenantAlertingConfigDto(
            row.NegativeSpikeThreshold,
            row.NegativeSpikeWindowMinutes,
            _protector.Unprotect(row.TelegramBotTokenEncrypted),
            row.TelegramChatId,
            row.WebhookUrl);
    }

    public async Task<TenantWeeklyDigestConfigDto?> GetWeeklyDigestConfigAsync(Guid tenantId, CancellationToken ct = default)
    {
        var row = await db.TenantSettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (row == null) return null;

        return new TenantWeeklyDigestConfigDto(
            row.WeeklyDigestEnabled,
            row.WeeklyDigestDayOfWeek,
            row.WeeklyDigestHour,
            row.WeeklyDigestMinute,
            ParseRecipients(row.WeeklyDigestRecipientsJson));
    }

    private static TenantSettingsViewDto MapView(TenantSetting row) => new()
    {
        TenantId = row.TenantId,
        NegativeSpikeThreshold = row.NegativeSpikeThreshold,
        NegativeSpikeWindowMinutes = row.NegativeSpikeWindowMinutes,
        HasTelegramBotToken = !string.IsNullOrWhiteSpace(row.TelegramBotTokenEncrypted),
        TelegramChatId = row.TelegramChatId,
        WebhookUrl = row.WebhookUrl,
        WeeklyDigestEnabled = row.WeeklyDigestEnabled,
        WeeklyDigestDayOfWeek = row.WeeklyDigestDayOfWeek,
        WeeklyDigestHour = row.WeeklyDigestHour,
        WeeklyDigestMinute = row.WeeklyDigestMinute,
        WeeklyDigestRecipients = ParseRecipients(row.WeeklyDigestRecipientsJson)
    };

    private static List<string> ParseRecipients(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch { return []; }
    }
}
