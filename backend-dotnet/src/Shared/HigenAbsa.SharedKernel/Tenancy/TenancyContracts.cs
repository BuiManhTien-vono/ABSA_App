namespace HigenAbsa.SharedKernel.Tenancy;

public static class TenantConstants
{
    public static readonly Guid DefaultTenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public const string ClaimType = "tenant_id";
    public const string HeaderName = "X-Tenant-Id";
}

/// <summary>
/// Đánh dấu mọi thực thể nghiệp vụ thuộc một Tenant cụ thể để áp dụng Global Query Filter và Interceptor.
/// </summary>
public interface ITenantEntity
{
    Guid TenantId { get; set; }
}

/// <summary>
/// Cung cấp TenantId hiện tại từ JWT Claim hoặc ngữ cảnh AsyncLocal cho các background worker/consumer.
/// </summary>
public interface ITenantProvider
{
    Guid CurrentTenantId { get; }
    bool HasExplicitTenant { get; }
    bool IsSuperAdmin { get; }
}

/// <summary>
/// Ngữ cảnh Tenant theo luồng thực thi (AsyncLocal) cho các BackgroundService và RabbitMQ Consumer.
/// </summary>
public static class AmbientTenantContext
{
    private sealed record TenantScopeState(Guid TenantId, bool IsSuperAdmin);
    private static readonly AsyncLocal<TenantScopeState?> Current = new();

    public static Guid? CurrentTenantId => Current.Value?.TenantId;
    public static bool? CurrentIsSuperAdmin => Current.Value?.IsSuperAdmin;

    public static IDisposable Use(Guid tenantId, bool isSuperAdmin = false)
    {
        var previous = Current.Value;
        Current.Value = new TenantScopeState(tenantId, isSuperAdmin);
        return new RestoreScope(previous);
    }

    private sealed class RestoreScope(TenantScopeState? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}

/// <summary>
/// Ngoại lệ bảo mật khi phát hiện truy cập hoặc sửa đổi dữ liệu chéo Tenant (IDOR).
/// </summary>
public sealed class TenantAccessDeniedException(string message = "Cross-tenant access denied.")
    : UnauthorizedAccessException(message);

/// <summary>
/// Hợp đồng kiểm tra và trừ hạn mức phân tích đánh giá hàng tháng của Tenant.
/// </summary>
public interface ITenantQuotaContract
{
    Task<bool> TryConsumeMonthlyQuotaAsync(Guid tenantId, int count = 1, CancellationToken cancellationToken = default);
    Task RefundMonthlyQuotaAsync(Guid tenantId, int count = 1, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Hợp đồng truy vấn danh sách các Tenant đang hoạt động (dùng cho Worker định kỳ đa Tenant).
/// </summary>
public interface ITenantDirectoryContract
{
    Task<IReadOnlyList<Guid>> GetActiveTenantIdsAsync(CancellationToken cancellationToken = default);
}

