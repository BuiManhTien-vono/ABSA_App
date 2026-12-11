using HigenAbsa.SharedKernel.Auditing;

namespace HigenAbsa.Infrastructure.Auditing;

/// <summary>Sink mặc định (no-op) cho host không nạp Reporting Module (vd. Inference Worker).</summary>
public sealed class NullAuditTrailSink : IAuditTrailSink
{
    public Task WriteAsync(IReadOnlyList<AuditTrailEntry> entries, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

