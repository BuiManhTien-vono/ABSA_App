using MassTransit;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure.Messaging;

public sealed class IntegrationEventMassTransitConsumer<TEvent>(
    LocalEventDispatcher localDispatcher) : IConsumer<TEvent>
    where TEvent : class, IIntegrationEvent
{
    public async Task Consume(ConsumeContext<TEvent> context)
    {
        var tenantId = context.Message.TenantId != Guid.Empty
            ? context.Message.TenantId
            : TenantConstants.DefaultTenantId;

        await localDispatcher.DispatchAsync(
            context.Message,
            tenantId,
            throwOnHandlerFailure: true,
            context.CancellationToken);
    }
}

