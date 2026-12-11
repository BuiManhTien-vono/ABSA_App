using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Engagement.Application.Handlers;

public sealed class NegativeReviewDetectedEventHandler(
    EngagementDbContext db,
    INotificationService? notificationService = null,
    INegativeSpikeDetector? spikeDetector = null) : IIntegrationEventHandler<NegativeReviewDetectedIntegrationEvent>
{
    public async Task HandleAsync(
        NegativeReviewDetectedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var existing = await db.Tickets
            .AnyAsync(t => t.ReviewId == integrationEvent.ReviewId, cancellationToken);
        if (existing) return;

        var now = DateTimeOffset.UtcNow;
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            ReviewId = integrationEvent.ReviewId,
            StoreId = integrationEvent.StoreId,
            CustomerName = integrationEvent.CustomerName,
            CustomerPhone = integrationEvent.CustomerPhone,
            Title = integrationEvent.Title,
            Description = integrationEvent.Description,
            Priority = integrationEvent.Priority,
            Status = "OPEN",
            DueAt = TicketSlaPolicy.CalculateDueAt(integrationEvent.Priority, now),
            IsSlaBreached = false,
            CreatedAt = now
        };

        db.Tickets.Add(ticket);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (await db.Tickets.AsNoTracking().AnyAsync(t => t.ReviewId == integrationEvent.ReviewId, cancellationToken))
                return;
            throw;
        }

        if (notificationService != null)
        {
            var severity = integrationEvent.Priority is "URGENT" or "HIGH" ? "WARNING" : "INFO";

            await notificationService.CreateAndDispatchAsync(
                userId: null,
                storeId: integrationEvent.StoreId,
                type: "NEGATIVE_REVIEW",
                severity: severity,
                title: integrationEvent.Title,
                message: $"Phát hiện đánh giá tiêu cực từ {integrationEvent.CustomerName}: {integrationEvent.Description}",
                referenceId: integrationEvent.ReviewId,
                referenceType: "REVIEW",
                ct: cancellationToken);

            await notificationService.CreateAndDispatchAsync(
                userId: null,
                storeId: integrationEvent.StoreId,
                type: "TICKET_CREATED",
                severity: severity,
                title: $"Ticket mới [{integrationEvent.Priority}]: {integrationEvent.Title}",
                message: $"Ticket CSKH vừa được tạo tự động cho khách hàng {integrationEvent.CustomerName}.",
                referenceId: ticket.Id,
                referenceType: "TICKET",
                ct: cancellationToken);
        }

        if (spikeDetector != null)
        {
            int inferredRating = integrationEvent.Priority == "URGENT" ? 1 : integrationEvent.Priority == "HIGH" ? 2 : 3;
            await spikeDetector.RecordAndCheckSpikeAsync(
                integrationEvent.StoreId,
                integrationEvent.ReviewId,
                "NEG",
                inferredRating,
                integrationEvent.Title,
                integrationEvent.Description,
                cancellationToken);
        }
    }
}

