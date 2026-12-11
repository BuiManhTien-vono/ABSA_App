namespace HigenAbsa.SharedKernel.Domain;

/// <summary>
/// Quy chuẩn ánh xạ số sao đánh giá sang mức độ ưu tiên Ticket CSKH thống nhất toàn hệ thống.
/// </summary>
public static class TicketPriorityPolicy
{
    public static string FromRating(int rating) =>
        rating <= 1 ? "URGENT"
        : rating == 2 ? "HIGH"
        : rating == 3 ? "MEDIUM"
        : "LOW";
}

