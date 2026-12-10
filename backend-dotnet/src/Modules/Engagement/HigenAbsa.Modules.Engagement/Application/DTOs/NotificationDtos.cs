namespace HigenAbsa.Modules.Engagement.Application.DTOs;

public class NotificationDto
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public Guid? StoreId { get; set; }
    public string Type { get; set; } = "";
    public string Severity { get; set; } = "INFO";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public Guid? ReferenceId { get; set; }
    public string? ReferenceType { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class NotificationPageDto
{
    public List<NotificationDto> Items { get; set; } = [];
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int UnreadCount { get; set; }
}

