using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure.Events;

/// <summary>
/// Triển khai In-Memory Event Bus giúp các Module trong kiến trúc Modular Monolith
/// giao tiếp lỏng (Loose-coupling) với khả năng cô lập lỗi từng handler và ghi nhận thời gian xử lý.
/// </summary>
public sealed class InMemoryEventBus(
    IServiceScopeFactory scopeFactory,
    ILogger<InMemoryEventBus>? logger = null) : IInMemoryEventBus
{
    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        using var tenantScope = integrationEvent.TenantId != TenantConstants.DefaultTenantId
            ? AmbientTenantContext.Use(integrationEvent.TenantId)
            : null;

        using var scope = scopeFactory.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IIntegrationEventHandler<TEvent>>();

        foreach (var handler in handlers)
        {
            var handlerName = handler.GetType().Name;
            var sw = Stopwatch.StartNew();
            try
            {
                await handler.HandleAsync(integrationEvent, cancellationToken);
                logger?.LogDebug(
                    "Handled integration event {EventType} ({EventId}) by {Handler} in {ElapsedMs}ms",
                    typeof(TEvent).Name, integrationEvent.EventId, handlerName, sw.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Cô lập ngoại lệ theo từng handler để một subscriber lỗi không làm đổ luồng chính
                // hoặc chặn các module subscriber còn lại.
                logger?.LogError(
                    ex,
                    "Integration event handler {Handler} failed for {EventType} ({EventId}) after {ElapsedMs}ms",
                    handlerName, typeof(TEvent).Name, integrationEvent.EventId, sw.ElapsedMilliseconds);
            }
        }
    }
}
