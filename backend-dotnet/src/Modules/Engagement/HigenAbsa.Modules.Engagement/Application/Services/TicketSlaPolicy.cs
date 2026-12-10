namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// P2-ENG-03: Chính sách tính hạn cam kết SLA và leo thang mức độ ưu tiên Ticket.
/// URGENT (+2h), HIGH (+6h), MEDIUM (+24h), LOW (+48h).
/// </summary>
public static class TicketSlaPolicy
{
    public static DateTimeOffset CalculateDueAt(string? priority, DateTimeOffset createdAt) =>
        (priority ?? "MEDIUM").Trim().ToUpperInvariant() switch
        {
            "URGENT" => createdAt.AddHours(2),
            "HIGH" => createdAt.AddHours(6),
            "MEDIUM" => createdAt.AddHours(24),
            "LOW" => createdAt.AddHours(48),
            _ => createdAt.AddHours(24)
        };

    public static string EscalatePriority(string? priority) =>
        (priority ?? "MEDIUM").Trim().ToUpperInvariant() switch
        {
            "LOW" => "MEDIUM",
            "MEDIUM" => "HIGH",
            "HIGH" => "URGENT",
            "URGENT" => "URGENT",
            _ => "HIGH"
        };
}

