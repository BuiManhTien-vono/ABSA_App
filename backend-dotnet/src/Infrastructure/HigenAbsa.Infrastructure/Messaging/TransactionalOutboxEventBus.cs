using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure.Messaging;

public sealed class TransactionalOutboxEventBus(
    IServiceScopeFactory scopeFactory,
    LocalEventDispatcher localDispatcher,
    MessagingOptions options,
    ILogger<TransactionalOutboxEventBus> logger,
    ITenantProvider? tenantProvider = null) : IInMemoryEventBus
{
    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        var effectiveTenant = integrationEvent.TenantId != TenantConstants.DefaultTenantId
            ? integrationEvent.TenantId
            : (tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId);

        var stampedEvent = IntegrationEventSerializer.StampTenant(integrationEvent, effectiveTenant);

        if (!options.UseOutbox)
        {
            await localDispatcher.DispatchAsync(stampedEvent, effectiveTenant, throwOnHandlerFailure: false, cancellationToken);
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var outboxDb = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();

        var exists = await outboxDb.OutboxMessages
            .AsNoTracking()
            .AnyAsync(m => m.EventId == stampedEvent.EventId, cancellationToken);
        if (exists)
            return;

        outboxDb.OutboxMessages.Add(new OutboxMessage
        {
            EventId = stampedEvent.EventId,
            TenantId = effectiveTenant,
            EventType = stampedEvent.GetType().FullName ?? stampedEvent.GetType().Name,
            PayloadJson = IntegrationEventSerializer.Serialize(stampedEvent),
            OccurredOnUtc = stampedEvent.OccurredOnUtc
        });

        await outboxDb.SaveChangesAsync(cancellationToken);

        logger.LogDebug(
            "Enqueued event {EventType} ({EventId}) to Outbox for tenant {TenantId}",
            typeof(TEvent).Name,
            stampedEvent.EventId,
            effectiveTenant);
    }
}

