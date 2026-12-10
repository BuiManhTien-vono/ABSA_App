using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure.Messaging;

public sealed class LocalEventDispatcher(
    IServiceScopeFactory scopeFactory,
    ILogger<LocalEventDispatcher> logger)
{
    private static readonly MethodInfo DispatchTypedMethod = typeof(LocalEventDispatcher)
        .GetMethod(nameof(DispatchAsync), BindingFlags.Public | BindingFlags.Instance)!;

    public Task DispatchObjectAsync(
        object integrationEvent,
        Guid tenantId,
        bool throwOnHandlerFailure = true,
        CancellationToken cancellationToken = default)
    {
        if (integrationEvent is not IIntegrationEvent typed)
            throw new InvalidOperationException($"Object of type '{integrationEvent.GetType().Name}' does not implement {nameof(IIntegrationEvent)}.");

        var effectiveTenant = tenantId != TenantConstants.DefaultTenantId ? tenantId : typed.TenantId;
        var generic = DispatchTypedMethod.MakeGenericMethod(integrationEvent.GetType());
        return (Task)generic.Invoke(this, [integrationEvent, effectiveTenant, throwOnHandlerFailure, cancellationToken])!;
    }

    public async Task DispatchAsync<TEvent>(
        TEvent integrationEvent,
        Guid tenantId,
        bool throwOnHandlerFailure = true,
        CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        using var _ = AmbientTenantContext.Use(tenantId);
        using var scope = scopeFactory.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IIntegrationEventHandler<TEvent>>().ToList();

        if (handlers.Count == 0)
            return;

        List<Exception>? failures = null;
        foreach (var handler in handlers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await handler.HandleAsync(integrationEvent, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Error executing handler {Handler} for event {EventType} ({EventId}) in tenant {TenantId}",
                    handler.GetType().Name,
                    typeof(TEvent).Name,
                    integrationEvent.EventId,
                    tenantId);

                if (throwOnHandlerFailure)
                {
                    failures ??= [];
                    failures.Add(ex);
                }
            }
        }

        if (failures is { Count: 1 })
            throw failures[0];

        if (failures is { Count: > 1 })
            throw new AggregateException(failures);
    }
}

