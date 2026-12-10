using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Domain;
using HigenAbsa.Modules.Security.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Security.Endpoints;

/// <summary>
/// P3-SAAS-01: API Quản trị Tenant đa khách hàng dành riêng cho SUPER_ADMIN.
/// </summary>
[ApiController]
[Route("api/v1/tenants")]
[Authorize(Roles = "SUPER_ADMIN")]
public class TenantController(SecurityDbContext db) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<TenantDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenants(CancellationToken ct = default)
    {
        var list = await db.Tenants
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new TenantDto
            {
                Id = t.Id,
                Name = t.Name,
                PlanTier = t.PlanTier,
                IsActive = t.IsActive,
                QuotaPerMonth = t.QuotaPerMonth,
                UsedQuotaThisMonth = t.UsedQuotaThisMonth,
                CreatedAt = t.CreatedAt
            })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost]
    [ProducesResponseType(typeof(TenantDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateTenant([FromBody] CreateTenantRequest request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            PlanTier = request.PlanTier.Trim().ToUpperInvariant(),
            IsActive = true,
            QuotaPerMonth = request.QuotaPerMonth,
            UsedQuotaThisMonth = 0,
            QuotaPeriodStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero),
            CreatedAt = now
        };

        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(ct);

        return Created($"/api/v1/tenants/{tenant.Id}", MapToDto(tenant));
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(TenantDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateTenant(Guid id, [FromBody] UpdateTenantRequest request, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.FindAsync([id], ct);
        if (tenant == null) return NotFound(new { detail = "Tenant not found." });

        if (!string.IsNullOrWhiteSpace(request.Name)) tenant.Name = request.Name.Trim();
        if (!string.IsNullOrWhiteSpace(request.PlanTier)) tenant.PlanTier = request.PlanTier.Trim().ToUpperInvariant();
        if (request.IsActive.HasValue) tenant.IsActive = request.IsActive.Value;
        if (request.QuotaPerMonth.HasValue) tenant.QuotaPerMonth = request.QuotaPerMonth.Value;
        tenant.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Ok(MapToDto(tenant));
    }

    private static TenantDto MapToDto(Tenant t) => new()
    {
        Id = t.Id,
        Name = t.Name,
        PlanTier = t.PlanTier,
        IsActive = t.IsActive,
        QuotaPerMonth = t.QuotaPerMonth,
        UsedQuotaThisMonth = t.UsedQuotaThisMonth,
        CreatedAt = t.CreatedAt
    };
}

