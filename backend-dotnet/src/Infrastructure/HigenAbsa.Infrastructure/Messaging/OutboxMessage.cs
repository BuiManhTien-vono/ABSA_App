using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure.Messaging;

public sealed class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public string EventType { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = string.Empty;
    public DateTimeOffset OccurredOnUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedOnUtc { get; set; }
    public int RetryCount { get; set; }
    public DateTimeOffset? NextRetryAtUtc { get; set; }
    public string? LastError { get; set; }
    public bool IsDeadLettered { get; set; }
    public string? LockedBy { get; set; }
    public DateTimeOffset? LockedUntilUtc { get; set; }
}

