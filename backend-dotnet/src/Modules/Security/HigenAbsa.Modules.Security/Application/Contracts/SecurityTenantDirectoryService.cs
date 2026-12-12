using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Security.Application.Contracts;

public sealed class SecurityTenantDirectoryService(SecurityDbContext db) : ITenantDirectoryContract
{
    public async Task<IReadOnlyList<Guid>> GetActiveTenantIdsAsync(CancellationToken cancellationToken = default)
    {
        var ids = await db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(t => t.IsActive)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

        return ids.Count > 0 ? ids : [TenantConstants.DefaultTenantId];
    }
}

