using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Endpoints;
using HigenAbsa.Modules.Engagement.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Services;

public class NotificationService(
    EngagementDbContext db,
    IHubContext<NotificationHub>? hubContext = null,
    IExternalAlertClient? externalAlertClient = null,
    ILogger<NotificationService>? logger = null) : INotificationService
{
    public async Task<NotificationDto> CreateAndDispatchAsync(
        Guid? userId,
        Guid? storeId,
        string type,
        string severity,
        string title,
        string message,
        Guid? referenceId = null,
        string? referenceType = null,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var entity = new Notification
        {
            Id = Guid.NewGuid(),
            TenantId = db.CurrentTenantId,
            UserId = userId,
            StoreId = storeId,
            Type = type.Trim().ToUpperInvariant(),
            Severity = severity.Trim().ToUpperInvariant(),
            Title = title.Trim(),
            Message = message.Trim(),
            ReferenceId = referenceId,
            ReferenceType = referenceType,
            IsRead = false,
            CreatedAt = now
        };

        db.Notifications.Add(entity);
        await db.SaveChangesAsync(ct);

        var dto = MapToDto(entity);

        if (hubContext != null)
        {
            try
            {
                var targetGroup = userId.HasValue
                    ? NotificationHub.TenantUserGroup(entity.TenantId, userId.Value)
                    : NotificationHub.TenantAllStaffGroup(entity.TenantId);

                await hubContext.Clients.Group(targetGroup).SendAsync("ReceiveNotification", dto, ct);
            }
            catch (Exception ex)
            {
                // Cô lập lỗi SignalR để không làm hỏng luồng nghiệp vụ chính
                logger?.LogWarning(ex, "Failed to push SignalR notification {NotificationId}.", entity.Id);
            }
        }

        if (externalAlertClient != null &&
            (dto.Severity == "CRITICAL" || (dto.Type == "NEGATIVE_REVIEW" && dto.Severity == "WARNING")))
        {
            try
            {
                await externalAlertClient.SendAlertAsync(dto, ct);
            }
            catch (Exception ex)
            {
                // Cô lập lỗi mạng kênh cảnh báo ngoài
                logger?.LogWarning(ex, "External alert dispatch failed for notification {NotificationId}.", entity.Id);
            }
        }

        return dto;
    }

    public async Task<NotificationPageDto> GetNotificationsAsync(
        Guid userId,
        int page,
        int pageSize,
        bool unreadOnly = false,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var baseQuery = db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == null || n.UserId == userId);

        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead, ct);

        var filtered = unreadOnly
            ? baseQuery.Where(n => !n.IsRead)
            : baseQuery;

        var totalCount = await filtered.CountAsync(ct);
        var items = await filtered
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto
            {
                Id = n.Id,
                UserId = n.UserId,
                StoreId = n.StoreId,
                Type = n.Type,
                Severity = n.Severity,
                Title = n.Title,
                Message = n.Message,
                ReferenceId = n.ReferenceId,
                ReferenceType = n.ReferenceType,
                IsRead = n.IsRead,
                ReadAt = n.ReadAt,
                CreatedAt = n.CreatedAt
            })
            .ToListAsync(ct);

        return new NotificationPageDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            UnreadCount = unreadCount
        };
    }

    public async Task<NotificationDto?> MarkAsReadAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var entity = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && (n.UserId == null || n.UserId == userId), ct);

        if (entity == null) return null;

        if (!entity.IsRead)
        {
            entity.IsRead = true;
            entity.ReadAt = DateTimeOffset.UtcNow;
            entity.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return MapToDto(entity);
    }

    public async Task<int> MarkAllAsReadAsync(Guid userId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var unread = await db.Notifications
            .Where(n => (n.UserId == null || n.UserId == userId) && !n.IsRead)
            .ToListAsync(ct);

        if (unread.Count == 0) return 0;

        foreach (var n in unread)
        {
            n.IsRead = true;
            n.ReadAt = now;
            n.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    private static NotificationDto MapToDto(Notification n) => new()
    {
        Id = n.Id,
        UserId = n.UserId,
        StoreId = n.StoreId,
        Type = n.Type,
        Severity = n.Severity,
        Title = n.Title,
        Message = n.Message,
        ReferenceId = n.ReferenceId,
        ReferenceType = n.ReferenceType,
        IsRead = n.IsRead,
        ReadAt = n.ReadAt,
        CreatedAt = n.CreatedAt
    };
}
