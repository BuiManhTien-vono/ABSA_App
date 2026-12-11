using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Engagement.Endpoints;

/// <summary>
/// P2-ENG-01 & P3-SAAS-01: ASP.NET Core SignalR Hub đẩy thông báo sự cố thời gian thực, cô lập theo Tenant.
/// </summary>
[Authorize]
public class NotificationHub : Hub
{
    public static string TenantAllStaffGroup(Guid tenantId) => $"tenant:{tenantId}:all-staff";

    public static string TenantUserGroup(Guid tenantId, Guid userId) => $"tenant:{tenantId}:user:{userId}";

    private Guid ResolveTenantId()
    {
        var claim = Context.User?.FindFirstValue(TenantConstants.ClaimType);
        return Guid.TryParse(claim, out var parsed) && parsed != Guid.Empty
            ? parsed
            : TenantConstants.DefaultTenantId;
    }

    public override async Task OnConnectedAsync()
    {
        var tenantId = ResolveTenantId();
        await Groups.AddToGroupAsync(Context.ConnectionId, TenantAllStaffGroup(tenantId));

        var userIdClaim = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdClaim, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TenantUserGroup(tenantId, userId));
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var tenantId = ResolveTenantId();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TenantAllStaffGroup(tenantId));

        var userIdClaim = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdClaim, out var userId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, TenantUserGroup(tenantId, userId));
        }

        await base.OnDisconnectedAsync(exception);
    }
}

