using System.Security.Claims;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;

namespace HigenAbsa.Infrastructure.Tenancy;

/// <summary>
/// P3-SAAS-01: Đọc TenantId từ JWT Claim ("tenant_id") hoặc ngữ cảnh AsyncLocal cho Worker/Event Consumer.
/// </summary>
public sealed class HttpTenantProvider(IHttpContextAccessor? httpContextAccessor = null) : ITenantProvider
{
    public Guid CurrentTenantId
    {
        get
        {
            if (AmbientTenantContext.CurrentTenantId is Guid ambient && ambient != Guid.Empty)
                return ambient;

            var claim = httpContextAccessor?.HttpContext?.User?.FindFirstValue(TenantConstants.ClaimType);
            if (Guid.TryParse(claim, out var parsed) && parsed != Guid.Empty)
                return parsed;

            return TenantConstants.DefaultTenantId;
        }
    }

    public bool HasExplicitTenant
    {
        get
        {
            if (AmbientTenantContext.CurrentTenantId is Guid ambient && ambient != Guid.Empty)
                return true;

            var claim = httpContextAccessor?.HttpContext?.User?.FindFirstValue(TenantConstants.ClaimType);
            return Guid.TryParse(claim, out var parsed) && parsed != Guid.Empty;
        }
    }

    public bool IsSuperAdmin
    {
        get
        {
            if (AmbientTenantContext.CurrentIsSuperAdmin == true)
                return true;

            var user = httpContextAccessor?.HttpContext?.User;
            return user?.IsInRole("SUPER_ADMIN") == true
                || string.Equals(user?.FindFirstValue("role"), "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase);
        }
    }
}

