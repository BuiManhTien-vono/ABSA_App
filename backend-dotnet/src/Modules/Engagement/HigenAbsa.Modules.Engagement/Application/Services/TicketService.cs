using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Common;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Domain;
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
        int page, int pageSize, string? status, string? priority, Guid? assignedToUserId,
        Guid? storeId = null, string? platformCode = null)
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

        if (storeId.HasValue)
            query = query.Where(t => t.StoreId == storeId.Value);

        if (!string.IsNullOrWhiteSpace(platformCode))
        {
            var normalizedPlatform = platformCode.Trim().ToUpperInvariant();
            var allStores = await storeLookup.GetAllActiveStoresAsync();
            var platformStoreIds = allStores
                .Where(s => s.PlatformCode.Equals(normalizedPlatform, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.StoreId)
                .ToList();

            if (platformStoreIds.Count == 0)
                return new PagedResult<TicketListDto>([], 0, page, pageSize);

            query = query.Where(t => platformStoreIds.Contains(t.StoreId));
        }

        var paged = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new { Ticket = t, Total = query.Count() })
            .ToListAsync();

        var totalItems = paged.Count > 0
            ? paged[0].Total
            : (page > 1 ? await query.CountAsync() : 0);

        var tickets = paged.Select(x => x.Ticket).ToList();
        var reviewIds = tickets.Select(t => t.ReviewId).Distinct().ToList();
        var assigneeIds = tickets
            .Where(t => t.AssignedToUserId.HasValue)
            .Select(t => t.AssignedToUserId!.Value)
            .Distinct()
            .ToList();

        var reviewsById = reviewIds.Count > 0 ? await reviewLookup.GetByIdsAsync(reviewIds) : [];
        var missingStoreIds = tickets
            .Where(t => t.StoreId != Guid.Empty && (!reviewsById.TryGetValue(t.ReviewId, out var rv) || string.IsNullOrWhiteSpace(rv.StoreName)))
            .Select(t => t.StoreId)
            .Distinct()
            .ToList();
        var storesById = missingStoreIds.Count > 0 ? await storeLookup.GetByIdsAsync(missingStoreIds) : [];
        var usersById = assigneeIds.Count > 0 ? await userLookup.GetByIdsAsync(assigneeIds) : [];

        var items = new List<TicketListDto>(tickets.Count);
        foreach (var t in tickets)
        {
            reviewsById.TryGetValue(t.ReviewId, out var review);
            storesById.TryGetValue(t.StoreId, out var store);
            string? assignedToName = t.AssignedToUserId.HasValue && usersById.TryGetValue(t.AssignedToUserId.Value, out var u)
                ? u.FullName
                : null;

            items.Add(new TicketListDto
            {
                Id = t.Id,
                ReviewId = t.ReviewId,
                StoreId = t.StoreId,
                ReviewComment = review?.ReviewText ?? t.Description,
                ReviewRating = (byte)(review?.Rating ?? 1),
                CustomerName = t.CustomerName ?? review?.CustomerName,
                AssignedToName = assignedToName,
                StoreName = review?.StoreName ?? store?.StoreName,
                PlatformCode = review?.PlatformCode ?? store?.PlatformCode,
                ProductName = review?.ProductName,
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

    public async Task<TicketDetailDto> CreateTicketAsync(CreateTicketRequest request)
    {
        var review = await reviewLookup.GetByIdAsync(request.ReviewId)
            ?? throw new KeyNotFoundException($"Review '{request.ReviewId}' not found.");

        if (await db.Tickets.AnyAsync(t => t.ReviewId == request.ReviewId))
            throw new InvalidOperationException($"A ticket already exists for review '{request.ReviewId}'.");

        var now = DateTimeOffset.UtcNow;
        var priority = !string.IsNullOrWhiteSpace(request.Priority)
            ? request.Priority.Trim().ToUpperInvariant()
            : TicketPriorityPolicy.FromRating(review.Rating);
        var assigneeId = await RoundRobinAssigneeHelper.PickNextAsync(db, userLookup);

        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            ReviewId = review.ReviewId,
            StoreId = review.StoreId,
            CustomerName = string.IsNullOrWhiteSpace(request.CustomerName)
                ? (review.CustomerName ?? "Khách hàng")
                : request.CustomerName.Trim(),
            CustomerPhone = request.CustomerPhone?.Trim(),
            Title = request.Title.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? review.ReviewText : request.Description.Trim(),
            Priority = priority,
            Status = "OPEN",
            AssignedToUserId = assigneeId,
            DueAt = TicketSlaPolicy.CalculateDueAt(priority, now),
            IsSlaBreached = false,
            CreatedAt = now
        };

        db.Tickets.Add(ticket);
        await db.SaveChangesAsync();

        if (notificationService != null)
        {
            await notificationService.CreateAndDispatchAsync(
                userId: null,
                storeId: ticket.StoreId,
                type: "TICKET_CREATED",
                severity: ticket.Priority is "URGENT" or "HIGH" ? "WARNING" : "INFO",
                title: $"Ticket mới [{ticket.Priority}]: {ticket.Title}",
                message: $"Ticket CSKH vừa được tạo cho khách hàng {ticket.CustomerName}.",
                referenceId: ticket.Id,
                referenceType: "TICKET");
        }

        return (await GetTicketByIdAsync(ticket.Id))!;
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
            StoreId = ticket.StoreId,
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
            StoreName = storeName ?? review?.StoreName,
            PlatformCode = s?.PlatformCode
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

    public async Task<TicketStatsDto> GetTicketStatsAsync(Guid? storeId = null, string? platformCode = null)
    {
        // Luôn tính phân bổ theo từng Shop trên toàn Tenant để hiển thị lưới Gian hàng
        var byStoreRaw = await db.Tickets
            .AsNoTracking()
            .GroupBy(t => t.StoreId)
            .Select(g => new
            {
                StoreId = g.Key,
                TotalCount = g.Count(),
                OpenCount = g.Count(x => x.Status == "OPEN"),
                InProgressCount = g.Count(x => x.Status == "IN_PROGRESS"),
                ResolvedCount = g.Count(x => x.Status == "RESOLVED"),
                ClosedCount = g.Count(x => x.Status == "CLOSED"),
                UrgentCount = g.Count(x => (x.Priority == "URGENT" || x.Priority == "HIGH") && x.Status != "RESOLVED" && x.Status != "CLOSED"),
                SlaBreachedCount = g.Count(x => x.IsSlaBreached)
            })
            .ToListAsync();

        var allStoreIds = byStoreRaw.Select(x => x.StoreId).Where(id => id != Guid.Empty).Distinct().ToList();
        var storesById = allStoreIds.Count > 0 ? await storeLookup.GetByIdsAsync(allStoreIds) : [];

        var byStore = byStoreRaw.Select(g =>
        {
            storesById.TryGetValue(g.StoreId, out var st);
            return new TicketStoreStats
            {
                StoreId = g.StoreId,
                StoreName = st?.StoreName ?? "Gian hàng",
                PlatformCode = st?.PlatformCode ?? "",
                TotalCount = g.TotalCount,
                OpenCount = g.OpenCount,
                InProgressCount = g.InProgressCount,
                ResolvedCount = g.ResolvedCount,
                ClosedCount = g.ClosedCount,
                UrgentCount = g.UrgentCount,
                SlaBreachedCount = g.SlaBreachedCount
            };
        }).ToList();

        var filteredQuery = db.Tickets.AsNoTracking().AsQueryable();
        if (storeId.HasValue)
        {
            filteredQuery = filteredQuery.Where(t => t.StoreId == storeId.Value);
        }
        else if (!string.IsNullOrWhiteSpace(platformCode))
        {
            var normalizedPlatform = platformCode.Trim().ToUpperInvariant();
            var allActiveStores = await storeLookup.GetAllActiveStoresAsync();
            var platformStoreIds = allActiveStores
                .Where(s => s.PlatformCode.Equals(normalizedPlatform, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.StoreId)
                .ToList();
            filteredQuery = filteredQuery.Where(t => platformStoreIds.Contains(t.StoreId));
        }

        var stats = await filteredQuery
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var openCount = stats.FirstOrDefault(s => s.Status == "OPEN")?.Count ?? 0;
        var inProgressCount = stats.FirstOrDefault(s => s.Status == "IN_PROGRESS")?.Count ?? 0;
        var resolvedCount = stats.FirstOrDefault(s => s.Status == "RESOLVED")?.Count ?? 0;
        var closedCount = stats.FirstOrDefault(s => s.Status == "CLOSED")?.Count ?? 0;

        var urgentCount = await filteredQuery.CountAsync(t => t.Priority == "URGENT" && t.Status != "RESOLVED" && t.Status != "CLOSED");
        var highCount = await filteredQuery.CountAsync(t => t.Priority == "HIGH" && t.Status != "RESOLVED" && t.Status != "CLOSED");
        var slaBreachedCount = await filteredQuery.CountAsync(t => t.IsSlaBreached);

        var byAssigneeGroup = await filteredQuery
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
        var usersById = assigneeIds.Count > 0 ? await userLookup.GetByIdsAsync(assigneeIds) : [];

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
            ByAssignee = byAssignee,
            ByStore = byStore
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

    public async Task<List<TicketCommentDto>> GetCommentsAsync(Guid ticketId, CancellationToken ct = default)
    {
        return await db.TicketComments
            .AsNoTracking()
            .Where(c => c.TicketId == ticketId)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new TicketCommentDto
            {
                Id = c.Id,
                TicketId = c.TicketId,
                AuthorUserId = c.AuthorUserId,
                AuthorName = c.AuthorName,
                Content = c.Content,
                IsInternal = c.IsInternal,
                CreatedAt = c.CreatedAt
            })
            .ToListAsync(ct);
    }

    public async Task<TicketCommentDto?> AddCommentAsync(
        Guid ticketId, Guid authorUserId, CreateTicketCommentRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Content))
            throw new ArgumentException("Comment content cannot be empty.");

        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct);
        if (ticket == null) return null;

        var author = await userLookup.GetByIdAsync(authorUserId, ct);
        var comment = new TicketComment
        {
            Id = Guid.NewGuid(),
            TenantId = ticket.TenantId,
            TicketId = ticket.Id,
            AuthorUserId = authorUserId,
            AuthorName = author?.FullName ?? "Nhân viên CSKH",
            Content = request.Content.Trim(),
            IsInternal = request.IsInternal,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.TicketComments.Add(comment);
        await db.SaveChangesAsync(ct);

        return new TicketCommentDto
        {
            Id = comment.Id,
            TicketId = comment.TicketId,
            AuthorUserId = comment.AuthorUserId,
            AuthorName = comment.AuthorName,
            Content = comment.Content,
            IsInternal = comment.IsInternal,
            CreatedAt = comment.CreatedAt
        };
    }
}
