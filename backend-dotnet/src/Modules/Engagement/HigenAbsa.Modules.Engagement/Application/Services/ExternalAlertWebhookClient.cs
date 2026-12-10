using System.Text;
using System.Text.Json;
using HigenAbsa.Modules.Engagement.Application.DTOs;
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
    ILogger<ExternalAlertWebhookClient> logger) : IExternalAlertClient
{
    public async Task SendAlertAsync(NotificationDto notification, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(options.TelegramBotToken) &&
            !string.IsNullOrWhiteSpace(options.TelegramChatId))
        {
            await SendTelegramAsync(notification, ct);
        }

        if (!string.IsNullOrWhiteSpace(options.WebhookUrl))
        {
            await SendGenericWebhookAsync(notification, ct);
        }
    }

    private async Task SendTelegramAsync(NotificationDto notification, CancellationToken ct)
    {
        try
        {
            var baseUrl = string.IsNullOrWhiteSpace(options.TelegramApiBaseUrl)
                ? "https://api.telegram.org"
                : options.TelegramApiBaseUrl.TrimEnd('/');
            var endpoint = $"{baseUrl}/bot{options.TelegramBotToken!.Trim()}/sendMessage";

            var text = $"[{notification.Severity}] {notification.Title}\n{notification.Message}";
            var payload = new
            {
                chat_id = options.TelegramChatId!.Trim(),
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

    private async Task SendGenericWebhookAsync(NotificationDto notification, CancellationToken ct)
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

            using var req = new HttpRequestMessage(HttpMethod.Post, options.WebhookUrl!.Trim())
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

