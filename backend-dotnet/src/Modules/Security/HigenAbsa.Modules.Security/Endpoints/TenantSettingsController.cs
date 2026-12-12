using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Application.Services;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HigenAbsa.Modules.Security.Endpoints;

[ApiController]
[Route("api/v1/settings")]
[Authorize(Roles = "ADMIN,SUPER_ADMIN")]
public sealed class TenantSettingsController(
    ITenantSettingsService settingsService,
    ITenantProvider tenantProvider) : ControllerBase
{
    [HttpGet("tenant")]
    public async Task<IActionResult> GetTenantSettings(CancellationToken ct = default)
    {
        var dto = await settingsService.GetForTenantAsync(tenantProvider.CurrentTenantId, ct);
        return Ok(dto);
    }

    [HttpPut("tenant")]
    public async Task<IActionResult> UpdateTenantSettings(
        [FromBody] UpdateTenantSettingsRequest request,
        CancellationToken ct = default)
    {
        var dto = await settingsService.UpsertForTenantAsync(tenantProvider.CurrentTenantId, request, ct);
        return Ok(dto);
    }
}
