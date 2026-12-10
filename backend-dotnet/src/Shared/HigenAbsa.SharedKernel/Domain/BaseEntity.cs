using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.SharedKernel.Domain;

/// <summary>
/// Lớp cơ sở cho mọi thực thể nghiệp vụ (Entity) trong toàn bộ các Module.
/// </summary>
public abstract class BaseEntity : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }

    public void MarkUpdated()
    {
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
