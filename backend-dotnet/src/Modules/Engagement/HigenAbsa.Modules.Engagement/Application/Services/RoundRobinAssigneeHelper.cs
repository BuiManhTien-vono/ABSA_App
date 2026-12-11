using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// REQ-SYS-05 (NV7-A): Phân công Ticket tự động theo tải ít nhất / vòng tròn cho nhân viên CSKH_STAFF đang hoạt động.
/// </summary>
public static class RoundRobinAssigneeHelper
{
    public static async Task<Guid?> PickNextAsync(
        EngagementDbContext db,
        IUserLookupContract? userLookup,
        CancellationToken ct = default)
    {
        if (userLookup == null) return null;

        var staff = await userLookup.GetActiveUsersByRolesAsync(["CSKH_STAFF"], ct);
        if (staff.Count == 0) return null;

        var staffIds = staff.Select(s => s.UserId).ToHashSet();
        var activeLoads = await db.Tickets
            .AsNoTracking()
            .Where(t => t.AssignedToUserId != null
                        && staffIds.Contains(t.AssignedToUserId.Value)
                        && (t.Status == "OPEN" || t.Status == "IN_PROGRESS"))
            .GroupBy(t => t.AssignedToUserId!.Value)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        return staff
            .OrderBy(s => activeLoads.GetValueOrDefault(s.UserId, 0))
            .ThenBy(s => s.UserId)
            .First()
            .UserId;
    }
}
