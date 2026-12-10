namespace HigenAbsa.Modules.Engagement.Application.DTOs;

public class AlertingOptions
{
    public const string SectionName = "Alerting";

    public int NegativeSpikeThreshold { get; set; } = 3;
    public int NegativeSpikeWindowMinutes { get; set; } = 60;
    public string? TelegramBotToken { get; set; }
    public string? TelegramChatId { get; set; }
    public string TelegramApiBaseUrl { get; set; } = "https://api.telegram.org";
    public string? WebhookUrl { get; set; }
    public int SlaScanIntervalSeconds { get; set; } = 60;
}

