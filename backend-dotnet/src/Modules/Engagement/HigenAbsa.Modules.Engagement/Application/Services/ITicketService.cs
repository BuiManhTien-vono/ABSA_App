using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.SharedKernel.Common;

namespace HigenAbsa.Modules.Engagement.Application.Services;

public interface ITicketService
{
    Task<PagedResult<TicketListDto>> GetTicketsAsync(
        int page, int pageSize, string? status, string? priority, Guid? assignedToUserId,
        Guid? storeId = null, string? platformCode = null);
    Task<TicketDetailDto?> GetTicketByIdAsync(Guid id);
    Task<TicketDetailDto> CreateTicketAsync(CreateTicketRequest request);
    Task<TicketDetailDto?> AssignTicketAsync(Guid id, Guid userId);
    Task<TicketDetailDto?> UpdateTicketStatusAsync(Guid id, string status);
    Task<TicketDetailDto?> ResolveTicketAsync(Guid id, string resolutionNotes);
    Task<TicketStatsDto> GetTicketStatsAsync(Guid? storeId = null, string? platformCode = null);
    Task<int> EscalateOverdueTicketsAsync(DateTimeOffset nowUtc, CancellationToken ct = default);
    Task<List<TicketCommentDto>> GetCommentsAsync(Guid ticketId, CancellationToken ct = default);
    Task<TicketCommentDto?> AddCommentAsync(Guid ticketId, Guid authorUserId, CreateTicketCommentRequest request, CancellationToken ct = default);
}

