using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Security.Application.Services;

/// <summary>
/// P3-SAAS-01: Kiểm tra và trừ hạn mức phân tích đánh giá hàng tháng theo từng Tenant.
/// </summary>
public sealed class TenantQuotaService(SecurityDbContext db) : ITenantQuotaContract
{
    public async Task<bool> TryConsumeMonthlyQuotaAsync(
        Guid tenantId,
        int count = 1,
        CancellationToken cancellationToken = default)
    {
        if (count <= 0) return true;
        var targetId = tenantId == Guid.Empty ? TenantConstants.DefaultTenantId : tenantId;
        var now = DateTimeOffset.UtcNow;
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);

        if (db.Database.IsRelational())
        {
            await db.Tenants
                .Where(t => t.Id == targetId && t.IsActive && t.QuotaPeriodStart < monthStart)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.UsedQuotaThisMonth, 0)
                    .SetProperty(t => t.QuotaPeriodStart, monthStart)
                    .SetProperty(t => t.UpdatedAt, now), cancellationToken);

            var updated = await db.Tenants
                .Where(t => t.Id == targetId && t.IsActive && t.UsedQuotaThisMonth + count <= t.QuotaPerMonth)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.UsedQuotaThisMonth, t => t.UsedQuotaThisMonth + count)
                    .SetProperty(t => t.UpdatedAt, now), cancellationToken);

            if (updated > 0)
                return true;

            if (targetId == TenantConstants.DefaultTenantId
                && !await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == targetId, cancellationToken))
            {
                return true;
            }

            return false;
        }

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == targetId, cancellationToken);
        if (tenant == null)
        {
            // Cho phép Tenant mặc định hoạt động nếu chưa seed bảng Tenants trong môi trường test nhẹ
            return targetId == TenantConstants.DefaultTenantId;
        }

        if (!tenant.IsActive)
            return false;

        if (tenant.QuotaPeriodStart < monthStart)
        {
            tenant.UsedQuotaThisMonth = 0;
            tenant.QuotaPeriodStart = monthStart;
        }

        if (tenant.UsedQuotaThisMonth + count > tenant.QuotaPerMonth)
            return false;

        tenant.UsedQuotaThisMonth += count;
        tenant.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task RefundMonthlyQuotaAsync(
        Guid tenantId,
        int count = 1,
        CancellationToken cancellationToken = default)
    {
        if (count <= 0) return;
        var targetId = tenantId == Guid.Empty ? TenantConstants.DefaultTenantId : tenantId;
        var now = DateTimeOffset.UtcNow;

        if (db.Database.IsRelational())
        {
            await db.Tenants
                .Where(t => t.Id == targetId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(
                        t => t.UsedQuotaThisMonth,
                        t => t.UsedQuotaThisMonth >= count ? t.UsedQuotaThisMonth - count : 0)
                    .SetProperty(t => t.UpdatedAt, now), cancellationToken);
            return;
        }

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == targetId, cancellationToken);
        if (tenant == null) return;

        tenant.UsedQuotaThisMonth = Math.Max(0, tenant.UsedQuotaThisMonth - count);
        tenant.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }
}

