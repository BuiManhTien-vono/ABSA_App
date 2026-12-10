using HigenAbsa.Modules.Engagement.Application.DTOs;

namespace HigenAbsa.Modules.Engagement.Application.Services;

public interface INotificationService
{
    Task<NotificationDto> CreateAndDispatchAsync(
        Guid? userId,
        Guid? storeId,
        string type,
        string severity,
        string title,
        string message,
        Guid? referenceId = null,
        string? referenceType = null,
        CancellationToken ct = default);

    Task<NotificationPageDto> GetNotificationsAsync(
        Guid userId,
        int page,
        int pageSize,
        bool unreadOnly = false,
        CancellationToken ct = default);

    Task<NotificationDto?> MarkAsReadAsync(Guid id, Guid userId, CancellationToken ct = default);
    Task<int> MarkAllAsReadAsync(Guid userId, CancellationToken ct = default);
}

