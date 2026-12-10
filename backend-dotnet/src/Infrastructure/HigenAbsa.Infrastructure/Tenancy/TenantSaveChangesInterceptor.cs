using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HigenAbsa.Infrastructure.Tenancy;

/// <summary>
/// P3-SAAS-01: Interceptor tự động điền TenantId khi tạo bản ghi mới và chặn sửa/xóa chéo Tenant (IDOR -> HTTP 403).
/// </summary>
public sealed class TenantSaveChangesInterceptor(ITenantProvider tenantProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        EnforceTenancy(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        EnforceTenancy(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void EnforceTenancy(DbContext? context)
    {
        if (context == null) return;

        var currentTenant = tenantProvider.CurrentTenantId;
        bool hasExplicit = tenantProvider.HasExplicitTenant;
        bool isSuperAdmin = tenantProvider.IsSuperAdmin;

        foreach (var entry in context.ChangeTracker.Entries<ITenantEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.TenantId == Guid.Empty)
                {
                    entry.Entity.TenantId = currentTenant;
                }
                else if (hasExplicit && !isSuperAdmin)
                {
                    if (entry.Entity.TenantId == TenantConstants.DefaultTenantId &&
                        currentTenant != TenantConstants.DefaultTenantId)
                    {
                        entry.Entity.TenantId = currentTenant;
                    }
                    else if (entry.Entity.TenantId != currentTenant)
                    {
                        throw new TenantAccessDeniedException(
                            $"Cross-tenant creation denied for {entry.Entity.GetType().Name}.");
                    }
                }
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                if (hasExplicit && !isSuperAdmin && entry.Entity.TenantId != currentTenant)
                {
                    throw new TenantAccessDeniedException(
                        $"Cross-tenant modification denied for {entry.Entity.GetType().Name}.");
                }
            }
        }
    }
}

