namespace HigenAbsa.Infrastructure.Messaging;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    public bool UseRabbitMq { get; set; }
    public bool UseOutbox { get; set; }
    public bool DisableLocalInferenceConsumer { get; set; }
    public bool EnableOutboxRelay { get; set; } = true;

    public string RabbitMqHost { get; set; } = "localhost";
    public ushort RabbitMqPort { get; set; } = 5672;
    public string RabbitMqVirtualHost { get; set; } = "/";
    public string RabbitMqUsername { get; set; } = "guest";
    public string RabbitMqPassword { get; set; } = "guest";

    public int MaxRetries { get; set; } = 5;
    public int PollIntervalMs { get; set; } = 500;
    public int BatchSize { get; set; } = 50;
    public int LockTimeoutSeconds { get; set; } = 30;
    public int WorkerConcurrency { get; set; } = 4;
}

