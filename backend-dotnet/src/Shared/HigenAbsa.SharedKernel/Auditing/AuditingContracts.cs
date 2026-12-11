namespace HigenAbsa.SharedKernel.Auditing;

/// <summary>
/// P1-BE-04: Cung cấp danh tính người dùng hiện tại (UserId, IpAddress) cho EF Audit Interceptor
/// mà không để Module nào phải phụ thuộc trực tiếp vào HttpContext.
/// </summary>
public interface ICurrentUserAccessor
{
    Guid? UserId { get; }
    string? IpAddress { get; }
}

/// <summary>
/// Đánh dấu thuộc tính nhạy cảm: giá trị luôn bị thay bằng "[REDACTED]" trong OldValuesJson / NewValuesJson.
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class AuditSensitiveAttribute : Attribute;

/// <summary>Một bản ghi audit CUD đã được chuẩn hóa, sẵn sàng ghi vào reporting.AuditLogs.</summary>
public sealed record AuditTrailEntry(
    Guid TenantId,
    Guid? UserId,
    string Action,
    string EntityName,
    string? EntityId,
    string? OldValuesJson,
    string? NewValuesJson,
    string? IpAddress);

/// <summary>
/// Cổng ghi audit do Reporting Module hiện thực hóa. Interceptor (Infrastructure) chỉ phụ thuộc hợp đồng này
/// nên các Module vẫn cô lập hoàn toàn.
/// </summary>
public interface IAuditTrailSink
{
    Task WriteAsync(IReadOnlyList<AuditTrailEntry> entries, CancellationToken cancellationToken = default);
}

