using System.Text;
using System.Text.Json;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Services;

public interface IExternalAlertClient
{
    Task SendAlertAsync(NotificationDto notification, CancellationToken ct = default);
}

/// <summary>
/// P2-ENG-02: Typed HttpClient (tích hợp Polly AddStandardResilienceHandler)
/// gửi cảnh báo đa kênh tới Telegram Bot API và Generic JSON Webhook (Zalo OA / Slack / MS Teams / n8n)
/// với cô lập lỗi mạng tuyệt đối (Fault Isolation).
/// </summary>
public sealed class ExternalAlertWebhookClient(
    HttpClient httpClient,
    AlertingOptions options,
    ILogger<ExternalAlertWebhookClient> logger,
    ITenantSettingsContract? tenantSettings = null,
    ITenantProvider? tenantProvider = null) : IExternalAlertClient
{
    public async Task SendAlertAsync(NotificationDto notification, CancellationToken ct = default)
    {
        TenantAlertingConfigDto? tenantCfg = null;
        if (tenantSettings != null && tenantProvider != null)
        {
            tenantCfg = await tenantSettings.GetAlertingConfigAsync(tenantProvider.CurrentTenantId, ct);
        }

        var botToken = !string.IsNullOrWhiteSpace(tenantCfg?.TelegramBotToken)
            ? tenantCfg.TelegramBotToken
            : options.TelegramBotToken;
        var chatId = !string.IsNullOrWhiteSpace(tenantCfg?.TelegramChatId)
            ? tenantCfg.TelegramChatId
            : options.TelegramChatId;
        var webhookUrl = !string.IsNullOrWhiteSpace(tenantCfg?.WebhookUrl)
            ? tenantCfg.WebhookUrl
            : options.WebhookUrl;

        if (!string.IsNullOrWhiteSpace(botToken) &&
            !string.IsNullOrWhiteSpace(chatId))
        {
            await SendTelegramAsync(notification, botToken, chatId, ct);
        }

        if (!string.IsNullOrWhiteSpace(webhookUrl))
        {
            await SendGenericWebhookAsync(notification, webhookUrl, ct);
        }
    }

    private async Task SendTelegramAsync(NotificationDto notification, string botToken, string chatId, CancellationToken ct)
    {
        try
        {
            var baseUrl = string.IsNullOrWhiteSpace(options.TelegramApiBaseUrl)
                ? "https://api.telegram.org"
                : options.TelegramApiBaseUrl.TrimEnd('/');
            var endpoint = $"{baseUrl}/bot{botToken.Trim()}/sendMessage";

            var text = $"[{notification.Severity}] {notification.Title}\n{notification.Message}";
            var payload = new
            {
                chat_id = chatId.Trim(),
                text
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using var resp = await httpClient.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Telegram alert returned HTTP {StatusCode} for notification {NotificationId} ({Type}).",
                    (int)resp.StatusCode, notification.Id, notification.Type);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Không ném ngoại lệ ra ngoài để cô lập lỗi kênh cảnh báo
            logger.LogWarning("Telegram alert cancelled for notification {NotificationId}.", notification.Id);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Failed to send Telegram alert for notification {NotificationId} ({Type}). Fault isolated.",
                notification.Id, notification.Type);
        }
    }

    private async Task SendGenericWebhookAsync(NotificationDto notification, string webhookUrl, CancellationToken ct)
    {
        try
        {
            var payload = new
            {
                event_type = notification.Type,
                severity = notification.Severity,
                store_id = notification.StoreId,
                title = notification.Title,
                message = notification.Message,
                text = $"[{notification.Severity}] {notification.Title}: {notification.Message}",
                reference_id = notification.ReferenceId,
                reference_type = notification.ReferenceType,
                timestamp = notification.CreatedAt
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, webhookUrl.Trim())
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using var resp = await httpClient.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "External webhook returned HTTP {StatusCode} for notification {NotificationId} ({Type}).",
                    (int)resp.StatusCode, notification.Id, notification.Type);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            logger.LogWarning("External webhook cancelled for notification {NotificationId}.", notification.Id);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Failed to send external webhook for notification {NotificationId} ({Type}). Fault isolated.",
                notification.Id, notification.Type);
        }
    }
}

