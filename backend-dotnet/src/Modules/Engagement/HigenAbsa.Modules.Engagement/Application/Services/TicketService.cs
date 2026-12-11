using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Common;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Engagement.Application.Services;

public class TicketService(
    EngagementDbContext db,
    IUserLookupContract userLookup,
    IStoreLookupContract storeLookup,
    IReviewLookupContract reviewLookup,
    IInferenceLookupContract inferenceLookup,
    INotificationService? notificationService = null,
    IServiceScopeFactory? scopeFactory = null) : ITicketService
{
    public async Task<PagedResult<TicketListDto>> GetTicketsAsync(
        int page, int pageSize, string? status, string? priority, Guid? assignedToUserId)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Tickets.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(t => t.Status == status.ToUpper());

        if (!string.IsNullOrWhiteSpace(priority))
            query = query.Where(t => t.Priority == priority.ToUpper());

        if (assignedToUserId.HasValue)
            query = query.Where(t => t.AssignedToUserId == assignedToUserId.Value);

        var totalItems = await query.CountAsync();

        var tickets = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var reviewIds = tickets.Select(t => t.ReviewId).Distinct().ToList();
        var assigneeIds = tickets
            .Where(t => t.AssignedToUserId.HasValue)
            .Select(t => t.AssignedToUserId!.Value)
            .Distinct()
            .ToList();

        var reviewsById = await reviewLookup.GetByIdsAsync(reviewIds);
        var usersById = await userLookup.GetByIdsAsync(assigneeIds);

        var items = new List<TicketListDto>(tickets.Count);
        foreach (var t in tickets)
        {
            reviewsById.TryGetValue(t.ReviewId, out var review);
            string? assignedToName = t.AssignedToUserId.HasValue && usersById.TryGetValue(t.AssignedToUserId.Value, out var u)
                ? u.FullName
                : null;

            items.Add(new TicketListDto
            {
                Id = t.Id,
                ReviewId = t.ReviewId,
                ReviewComment = review?.ReviewText ?? t.Description,
                ReviewRating = (byte)(review?.Rating ?? 1),
                CustomerName = t.CustomerName,
                AssignedToName = assignedToName,
                Priority = t.Priority,
                Status = t.Status,
                CreatedAt = t.CreatedAt,
                ResolvedAt = t.ResolvedAt,
                DueAt = t.DueAt,
                IsSlaBreached = t.IsSlaBreached,
                EscalatedAt = t.EscalatedAt
            });
        }

        return new PagedResult<TicketListDto>(items, totalItems, page, pageSize);
    }

    public async Task<TicketDetailDto?> GetTicketByIdAsync(Guid id)
    {
        var ticket = await db.Tickets.FindAsync(id);
        if (ticket == null) return null;

        var review = await reviewLookup.GetByIdAsync(ticket.ReviewId);
        var inference = await inferenceLookup.GetAnalysisByReviewIdAsync(ticket.ReviewId);

        string? assignedToName = null;
        if (ticket.AssignedToUserId.HasValue)
        {
            var u = await userLookup.GetByIdAsync(ticket.AssignedToUserId.Value);
            assignedToName = u?.FullName;
        }

        string? storeName = null;
        var s = await storeLookup.GetByIdAsync(ticket.StoreId);
        if (s != null) storeName = s.StoreName;

        return new TicketDetailDto
        {
            Id = ticket.Id,
            ReviewId = ticket.ReviewId,
            ReviewComment = review?.ReviewText ?? ticket.Description,
            ReviewRating = (byte)(review?.Rating ?? 1),
            CustomerName = ticket.CustomerName,
            AssignedToName = assignedToName,
            Priority = ticket.Priority,
            Status = ticket.Status,
            CreatedAt = ticket.CreatedAt,
            ResolvedAt = ticket.ResolvedAt,
            DueAt = ticket.DueAt,
            IsSlaBreached = ticket.IsSlaBreached,
            EscalatedAt = ticket.EscalatedAt,
            CustomerId = ticket.CustomerId,
            AssignedToUserId = ticket.AssignedToUserId,
            ResolutionNotes = ticket.ResolutionNote,
            OverallSentiment = inference?.OverallSentiment,
            CustomerInsight = inference?.RootCause,
            SuggestedSellerResponse = inference?.SuggestedResponse,
            ProductName = review?.ProductName,
            StoreName = storeName
        };
    }

    public async Task<TicketDetailDto?> AssignTicketAsync(Guid id, Guid userId)
    {
        var ticket = await db.Tickets.FindAsync(id);
        if (ticket == null) return null;

        var user = await userLookup.GetByIdAsync(userId)
            ?? throw new InvalidOperationException("Assigned user not found.");

        if (!user.IsActive)
            throw new InvalidOperationException("Cannot assign ticket to a deactivated staff account.");

        ticket.AssignedToUserId = userId;
        if (ticket.Status == "OPEN")
            ticket.Status = "IN_PROGRESS";
        ticket.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync();

        if (notificationService != null)
        {
            await notificationService.CreateAndDispatchAsync(
                userId: userId,
                storeId: ticket.StoreId,
                type: "TICKET_ASSIGNED",
                severity: ticket.Priority == "URGENT" ? "WARNING" : "INFO",
                title: $"Bạn được giao Ticket [{ticket.Priority}]",
                message: $"Ticket \"{ticket.Title}\" đã được phân công cho bạn xử lý.",
                referenceId: ticket.Id,
                referenceType: "TICKET");
        }

        return await GetTicketByIdAsync(id);
    }

    public async Task<TicketDetailDto?> UpdateTicketStatusAsync(Guid id, string status)
    {
        var ticket = await db.Tickets.FindAsync(id);
        if (ticket == null) return null;

        ticket.Status = status.ToUpper();
        if (ticket.Status is "RESOLVED" or "CLOSED")
            ticket.ResolvedAt ??= DateTimeOffset.UtcNow;
        else
            ticket.ResolvedAt = null;

        ticket.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync();
        return await GetTicketByIdAsync(id);
    }

    public async Task<TicketDetailDto?> ResolveTicketAsync(Guid id, string resolutionNotes)
    {
        var ticket = await db.Tickets.FindAsync(id);
        if (ticket == null) return null;

        ticket.Status = "RESOLVED";
        ticket.ResolutionNote = resolutionNotes.Trim();
        ticket.ResolvedAt = DateTimeOffset.UtcNow;
        ticket.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync();
        return await GetTicketByIdAsync(id);
    }

    public async Task<TicketStatsDto> GetTicketStatsAsync()
    {
        var stats = await db.Tickets
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var openCount = stats.FirstOrDefault(s => s.Status == "OPEN")?.Count ?? 0;
        var inProgressCount = stats.FirstOrDefault(s => s.Status == "IN_PROGRESS")?.Count ?? 0;
        var resolvedCount = stats.FirstOrDefault(s => s.Status == "RESOLVED")?.Count ?? 0;
        var closedCount = stats.FirstOrDefault(s => s.Status == "CLOSED")?.Count ?? 0;

        var urgentCount = await db.Tickets.CountAsync(t => t.Priority == "URGENT" && t.Status != "RESOLVED" && t.Status != "CLOSED");
        var highCount = await db.Tickets.CountAsync(t => t.Priority == "HIGH" && t.Status != "RESOLVED" && t.Status != "CLOSED");
        var slaBreachedCount = await db.Tickets.CountAsync(t => t.IsSlaBreached);

        var byAssigneeGroup = await db.Tickets
            .GroupBy(t => t.AssignedToUserId)
            .Select(g => new
            {
                UserId = g.Key,
                OpenCount = g.Count(x => x.Status == "OPEN"),
                InProgressCount = g.Count(x => x.Status == "IN_PROGRESS"),
                ResolvedCount = g.Count(x => x.Status == "RESOLVED" || x.Status == "CLOSED")
            })
            .ToListAsync();

        var assigneeIds = byAssigneeGroup
            .Where(g => g.UserId.HasValue)
            .Select(g => g.UserId!.Value)
            .Distinct()
            .ToList();
        var usersById = await userLookup.GetByIdsAsync(assigneeIds);

        var byAssignee = new List<TicketAssigneeStats>();
        foreach (var g in byAssigneeGroup)
        {
            string userName = "Chưa phân công";
            if (g.UserId.HasValue && usersById.TryGetValue(g.UserId.Value, out var u))
            {
                userName = u.FullName;
            }

            byAssignee.Add(new TicketAssigneeStats
            {
                UserId = g.UserId,
                UserName = userName,
                OpenCount = g.OpenCount,
                InProgressCount = g.InProgressCount,
                ResolvedCount = g.ResolvedCount
            });
        }

        return new TicketStatsDto
        {
            OpenCount = openCount,
            InProgressCount = inProgressCount,
            ResolvedCount = resolvedCount,
            ClosedCount = closedCount,
            TotalCount = openCount + inProgressCount + resolvedCount + closedCount,
            UrgentCount = urgentCount,
            HighCount = highCount,
            SlaBreachedCount = slaBreachedCount,
            ByAssignee = byAssignee
        };
    }

    public async Task<int> EscalateOverdueTicketsAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var overdueRefs = await db.Tickets
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(t => (t.Status == "OPEN" || t.Status == "IN_PROGRESS")
                && !t.IsSlaBreached
                && t.DueAt != null
                && t.DueAt < nowUtc)
            .Select(t => new { t.Id, t.TenantId })
            .ToListAsync(ct);

        if (overdueRefs.Count == 0)
            return 0;

        int totalEscalated = 0;
        foreach (var tenantGroup in overdueRefs.GroupBy(x => x.TenantId))
        {
            using var tenantCtx = AmbientTenantContext.Use(tenantGroup.Key);
            var ids = tenantGroup.Select(x => x.Id).ToList();

            if (scopeFactory != null)
            {
                using var tenantScope = scopeFactory.CreateScope();
                var tenantDb = tenantScope.ServiceProvider.GetRequiredService<EngagementDbContext>();
                var tenantNotifier = tenantScope.ServiceProvider.GetService<INotificationService>();
                totalEscalated += await EscalateTenantTicketsAsync(tenantDb, tenantNotifier, ids, nowUtc, useIgnoreFilters: false, ct);
            }
            else
            {
                totalEscalated += await EscalateTenantTicketsAsync(db, notificationService, ids, nowUtc, useIgnoreFilters: true, ct);
            }
        }

        return totalEscalated;
    }

    private static async Task<int> EscalateTenantTicketsAsync(
        EngagementDbContext targetDb,
        INotificationService? targetNotifier,
        List<Guid> ticketIds,
        DateTimeOffset nowUtc,
        bool useIgnoreFilters,
        CancellationToken ct)
    {
        IQueryable<Ticket> query = useIgnoreFilters
            ? targetDb.Tickets.IgnoreQueryFilters()
            : targetDb.Tickets;

        var tickets = await query
            .Where(t => ticketIds.Contains(t.Id) && !t.IsSlaBreached)
            .ToListAsync(ct);

        if (tickets.Count == 0)
            return 0;

        foreach (var ticket in tickets)
        {
            ticket.IsSlaBreached = true;
            ticket.EscalatedAt = nowUtc;
            ticket.Priority = TicketSlaPolicy.EscalatePriority(ticket.Priority);
            ticket.UpdatedAt = nowUtc;
        }

        await targetDb.SaveChangesAsync(ct);

        if (targetNotifier != null)
        {
            foreach (var ticket in tickets)
            {
                await targetNotifier.CreateAndDispatchAsync(
                    userId: ticket.AssignedToUserId,
                    storeId: ticket.StoreId,
                    type: "SLA_BREACHED",
                    severity: "CRITICAL",
                    title: $"Vi phạm SLA Ticket [{ticket.Priority}]: {ticket.Title}",
                    message: $"Ticket quá hạn xử lý ({ticket.DueAt:HH:mm dd/MM}) và đã tự động leo thang lên mức {ticket.Priority}.",
                    referenceId: ticket.Id,
                    referenceType: "TICKET",
                    ct: ct);
            }
        }

        return tickets.Count;
    }
}
