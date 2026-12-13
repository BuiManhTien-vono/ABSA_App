using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.SharedKernel.Common;

namespace HigenAbsa.Modules.Engagement.Endpoints;

[ApiController]
[Route("api/v1/tickets")]
[Authorize]
public class TicketController(ITicketService ticketService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<TicketListDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTickets(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? status = null,
        [FromQuery] string? priority = null,
        [FromQuery] Guid? assignedToUserId = null,
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null)
    {
        var result = await ticketService.GetTicketsAsync(page, pageSize, status, priority, assignedToUserId, storeId, platformCode);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTicketById(Guid id)
    {
        var ticket = await ticketService.GetTicketByIdAsync(id);
        if (ticket == null) return NotFound(new { detail = "Ticket not found." });
        return Ok(ticket);
    }

    [HttpPost]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateTicket([FromBody] CreateTicketRequest request)
    {
        try
        {
            var created = await ticketService.CreateTicketAsync(request);
            return CreatedAtAction(nameof(GetTicketById), new { id = created.Id }, created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { detail = ex.Message });
        }
    }

    [HttpPut("{id:guid}/assign")]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AssignTicket(Guid id, [FromBody] AssignTicketRequest request)
    {
        try
        {
            var ticket = await ticketService.AssignTicketAsync(id, request.UserId);
            if (ticket == null) return NotFound(new { detail = "Ticket not found." });
            return Ok(ticket);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
    }

    [HttpPut("{id:guid}/status")]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateTicketStatus(Guid id, [FromBody] UpdateTicketStatusRequest request)
    {
        var ticket = await ticketService.UpdateTicketStatusAsync(id, request.Status);
        if (ticket == null) return NotFound(new { detail = "Ticket not found." });
        return Ok(ticket);
    }

    [HttpPut("{id:guid}/resolve")]
    [ProducesResponseType(typeof(TicketDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResolveTicket(Guid id, [FromBody] ResolveTicketRequest request)
    {
        var ticket = await ticketService.ResolveTicketAsync(id, request.ResolutionNotes);
        if (ticket == null) return NotFound(new { detail = "Ticket not found." });
        return Ok(ticket);
    }

    [HttpGet("stats")]
    [ProducesResponseType(typeof(TicketStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTicketStats(
        [FromQuery] Guid? storeId = null,
        [FromQuery] string? platformCode = null)
    {
        var stats = await ticketService.GetTicketStatsAsync(storeId, platformCode);
        return Ok(stats);
    }

    [HttpGet("{id:guid}/comments")]
    [ProducesResponseType(typeof(List<TicketCommentDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTicketComments(Guid id, CancellationToken ct = default)
    {
        var comments = await ticketService.GetCommentsAsync(id, ct);
        return Ok(comments);
    }

    [HttpPost("{id:guid}/comments")]
    [ProducesResponseType(typeof(TicketCommentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddTicketComment(
        Guid id,
        [FromBody] CreateTicketCommentRequest request,
        CancellationToken ct = default)
    {
        var rawId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(rawId, out var userId))
            return Unauthorized(new { detail = "Invalid user claim." });

        try
        {
            var created = await ticketService.AddCommentAsync(id, userId, request, ct);
            if (created == null) return NotFound(new { detail = "Ticket not found." });
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
    }
}

