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
        => await PublishManyAsync([integrationEvent], cancellationToken);

    public async Task PublishManyAsync<TEvent>(
        IEnumerable<TEvent> integrationEvents, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        var list = integrationEvents as IReadOnlyList<TEvent> ?? integrationEvents.ToList();
        if (list.Count == 0) return;

        var stamped = new List<(TEvent Event, Guid TenantId)>(list.Count);
        foreach (var ev in list)
        {
            var tenant = ev.TenantId != TenantConstants.DefaultTenantId
                ? ev.TenantId
                : (tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId);
            stamped.Add((IntegrationEventSerializer.StampTenant(ev, tenant), tenant));
        }

        if (!options.UseOutbox)
        {
            foreach (var (ev, tenant) in stamped)
                await localDispatcher.DispatchAsync(ev, tenant, throwOnHandlerFailure: false, cancellationToken);
            return;
        }

        OutboxDbContext outboxDb;
        IServiceScope? scope = null;
        var ambientTx = AmbientOutboxTransaction.Current;
        if (ambientTx != null)
        {
            // Tham gia trực tiếp cùng DbConnection + DbTransaction của Module (Atomic Single-Transaction Outbox).
            var opts = new DbContextOptionsBuilder<OutboxDbContext>()
                .UseSqlServer(ambientTx.Connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", OutboxDbContext.SchemaName))
                .Options;
            outboxDb = new OutboxDbContext(opts);
            await outboxDb.Database.UseTransactionAsync(ambientTx.Transaction, cancellationToken);
        }
        else
        {
            scope = scopeFactory.CreateScope();
            outboxDb = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();
        }

        try
        {
            var eventIds = stamped.Select(x => x.Event.EventId).Distinct().ToList();
            var existingIds = (await outboxDb.OutboxMessages
                    .AsNoTracking()
                    .Where(m => eventIds.Contains(m.EventId))
                    .Select(m => m.EventId)
                    .ToListAsync(cancellationToken))
                .ToHashSet();

            var added = 0;
            foreach (var (ev, tenant) in stamped)
            {
                if (!existingIds.Add(ev.EventId)) continue;
                outboxDb.OutboxMessages.Add(new OutboxMessage
                {
                    EventId = ev.EventId,
                    TenantId = tenant,
                    EventType = ev.GetType().FullName ?? ev.GetType().Name,
                    PayloadJson = IntegrationEventSerializer.Serialize(ev),
                    OccurredOnUtc = ev.OccurredOnUtc
                });
                added++;
            }

            if (added > 0)
            {
                await outboxDb.SaveChangesAsync(cancellationToken);
                logger.LogDebug("Enqueued {Count} event(s) of {EventType} to Outbox.", added, typeof(TEvent).Name);
            }
        }
        finally
        {
            if (ambientTx != null) await outboxDb.DisposeAsync();
            scope?.Dispose();
        }
    }
}

