using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HigenAbsa.SharedKernel.Domain;

namespace HigenAbsa.Modules.Engagement.Domain;

[Table("ResponseTemplates", Schema = "engagement")]
public class ResponseTemplate : BaseEntity
{
    public Guid? StoreId { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = "";

    public byte? TargetRating { get; set; }

    [MaxLength(50)]
    public string? TargetSentiment { get; set; }

    [MaxLength(100)]
    public string? TargetAspect { get; set; }

    [Required]
    public string ContentTemplate { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public Guid? CreatedByUserId { get; set; }
}

[Table("AutomationRules", Schema = "engagement")]
public class AutomationRule : BaseEntity
{
    public Guid? StoreId { get; set; }

    [Required, MaxLength(200)]
    public string RuleName { get; set; } = "";

    public byte MinRating { get; set; } = 1;
    public byte MaxRating { get; set; } = 5;

    public string? ApplySentimentsJson { get; set; }

    [Required, MaxLength(50)]
    public string ActionType { get; set; } = "AUTO_REPLY_IMMEDIATELY";

    public int DelayMinutes { get; set; } = 0;

    public Guid? SelectedTemplateId { get; set; }
    public bool UseAiGenerative { get; set; } = false;
    public bool AutoCreateTicket { get; set; } = false;
    public bool IsEnabled { get; set; } = true;
}

[Table("ReviewResponses", Schema = "engagement")]
public class ReviewResponse : BaseEntity
{
    public Guid ReviewId { get; set; }

    [Required]
    public string ResponseText { get; set; } = "";

    [Required, MaxLength(50)]
    public string ResponseType { get; set; } = "AUTOMATIC"; // AUTOMATIC, MANUAL

    public Guid? TemplateId { get; set; }

    public string? AiGeneratedSuggestion { get; set; }

    public Guid? RespondedByUserId { get; set; }

    [MaxLength(100)]
    public string? PlatformResponseId { get; set; }

    [Required, MaxLength(50)]
    public string Status { get; set; } = "SENT"; // QUEUED, SENT, FAILED

    public string? ErrorMessage { get; set; }

    public DateTimeOffset SentAt { get; set; } = DateTimeOffset.UtcNow;
}

[Table("Tickets", Schema = "engagement")]
public class Ticket : BaseEntity
{
    public Guid ReviewId { get; set; }
    public Guid StoreId { get; set; }
    public Guid? CustomerId { get; set; }

    [MaxLength(150)]
    public string? CustomerName { get; set; }

    [MaxLength(50)]
    public string? CustomerPhone { get; set; }

    [Required, MaxLength(255)]
    public string Title { get; set; } = "";

    public string? Description { get; set; }

    [Required, MaxLength(50)]
    public string Priority { get; set; } = "MEDIUM"; // LOW, MEDIUM, HIGH, URGENT

    [Required, MaxLength(50)]
    public string Status { get; set; } = "OPEN"; // OPEN, IN_PROGRESS, RESOLVED, CLOSED

    public Guid? AssignedToUserId { get; set; }

    public string? ResolutionNote { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public DateTimeOffset? DueAt { get; set; }
    public bool IsSlaBreached { get; set; } = false;
    public DateTimeOffset? EscalatedAt { get; set; }
}

[Table("Notifications", Schema = "engagement")]
public class Notification : BaseEntity
{
    public Guid? UserId { get; set; } // null = thông báo chung cho toàn đội

    public Guid? StoreId { get; set; }

    [Required, MaxLength(50)]
    public string Type { get; set; } = "NEGATIVE_REVIEW"; // NEGATIVE_REVIEW, NEGATIVE_SPIKE, TICKET_CREATED, TICKET_ASSIGNED, SLA_BREACHED

    [Required, MaxLength(20)]
    public string Severity { get; set; } = "INFO"; // INFO, WARNING, CRITICAL

    [Required, MaxLength(255)]
    public string Title { get; set; } = "";

    [Required]
    public string Message { get; set; } = "";

    public Guid? ReferenceId { get; set; }

    [MaxLength(50)]
    public string? ReferenceType { get; set; }

    public bool IsRead { get; set; } = false;

    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>REQ-SYS-05 (NV7-D): Luồng bình luận nội bộ CSKH trên từng Ticket.</summary>
[Table("TicketComments", Schema = "engagement")]
public class TicketComment : BaseEntity
{
    public Guid TicketId { get; set; }

    public Guid AuthorUserId { get; set; }

    [Required, MaxLength(200)]
    public string AuthorName { get; set; } = "";

    [Required, MaxLength(2000)]
    public string Content { get; set; } = "";

    public bool IsInternal { get; set; } = true;
}


