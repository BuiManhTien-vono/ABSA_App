using System.Collections.Concurrent;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Infrastructure.Messaging;

public sealed class OutboxRelayWorker(
    IServiceScopeFactory scopeFactory,
    MessagingOptions options,
    ILogger<OutboxRelayWorker> logger) : BackgroundService
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> InMemoryLocks = new(StringComparer.Ordinal);
    private readonly string _workerId = $"{Environment.MachineName}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pollDelay = TimeSpan.FromMilliseconds(Math.Clamp(options.PollIntervalMs, 50, 30_000));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await ProcessPendingBatchAsync(stoppingToken);
                if (processed == 0)
                {
                    await Task.Delay(pollDelay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "OutboxRelayWorker iteration failed.");
                await Task.Delay(pollDelay, stoppingToken);
            }
        }
    }

    public async Task<int> ProcessPendingBatchAsync(CancellationToken cancellationToken = default)
    {
        var batch = await ClaimBatchAsync(cancellationToken);
        if (batch.Count == 0)
            return 0;

        var attempted = 0;
        for (var i = 0; i < batch.Count; i++)
        {
            var messageId = batch[i].Id;

            if (cancellationToken.IsCancellationRequested)
            {
                await ReleaseUnprocessedLocksAsync(batch.Skip(i).Select(b => b.Id).ToList());
                cancellationToken.ThrowIfCancellationRequested();
            }

            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();
                var msg = await db.OutboxMessages.FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);
                var checkNow = DateTimeOffset.UtcNow;
                if (msg == null
                    || msg.ProcessedOnUtc != null
                    || msg.IsDeadLettered
                    || msg.LockedBy != _workerId
                    || (msg.LockedUntilUtc.HasValue && msg.LockedUntilUtc.Value < checkNow))
                {
                    continue;
                }

                try
                {
                    var evt = IntegrationEventSerializer.Deserialize(msg.EventType, msg.PayloadJson, msg.TenantId);

                    if (options.UseRabbitMq)
                    {
                        var publishEndpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
                        await publishEndpoint.Publish(evt, evt.GetType(), cancellationToken);
                    }
                    else
                    {
                        var dispatcher = scope.ServiceProvider.GetRequiredService<LocalEventDispatcher>();
                        await dispatcher.DispatchObjectAsync(evt, msg.TenantId, throwOnHandlerFailure: true, cancellationToken);
                    }

                    msg.ProcessedOnUtc = DateTimeOffset.UtcNow;
                    msg.NextRetryAtUtc = null;
                    msg.LastError = null;
                    msg.LockedBy = null;
                    msg.LockedUntilUtc = null;
                }
                catch (OperationCanceledException)
                {
                    msg.LockedBy = null;
                    msg.LockedUntilUtc = null;
                    await db.SaveChangesAsync(CancellationToken.None);
                    await ReleaseUnprocessedLocksAsync(batch.Skip(i + 1).Select(b => b.Id).ToList());
                    throw;
                }
                catch (Exception ex)
                {
                    msg.RetryCount += 1;
                    msg.LastError = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                    msg.LockedBy = null;
                    msg.LockedUntilUtc = null;

                    var maxRetries = Math.Max(1, options.MaxRetries);
                    if (msg.RetryCount >= maxRetries)
                    {
                        msg.IsDeadLettered = true;
                        msg.NextRetryAtUtc = null;
                        logger.LogError(
                            ex,
                            "Outbox message {EventId} ({EventType}) exhausted {MaxRetries} retries and moved to Dead-Letter.",
                            msg.EventId,
                            msg.EventType,
                            maxRetries);
                    }
                    else
                    {
                        var backoffSeconds = Math.Pow(2, Math.Min(msg.RetryCount, 10));
                        msg.NextRetryAtUtc = DateTimeOffset.UtcNow.AddSeconds(backoffSeconds);
                        logger.LogWarning(
                            ex,
                            "Outbox message {EventId} failed attempt {RetryCount}/{MaxRetries}. Next retry at {NextRetry}.",
                            msg.EventId,
                            msg.RetryCount,
                            maxRetries,
                            msg.NextRetryAtUtc);
                    }
                }

                await db.SaveChangesAsync(CancellationToken.None);
                attempted++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
        }

        return attempted;
    }

    private async Task<List<OutboxMessage>> ClaimBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();

        var now = DateTimeOffset.UtcNow;
        var lockUntil = now.AddSeconds(Math.Clamp(options.LockTimeoutSeconds, 1, 300));
        var batchSize = Math.Clamp(options.BatchSize, 1, 500);

        if (db.Database.IsRelational())
        {
            var candidateIds = await db.OutboxMessages
                .Where(m => m.ProcessedOnUtc == null
                            && !m.IsDeadLettered
                            && (m.NextRetryAtUtc == null || m.NextRetryAtUtc <= now)
                            && (m.LockedUntilUtc == null || m.LockedUntilUtc < now))
                .OrderBy(m => m.OccurredOnUtc)
                .Select(m => m.Id)
                .Take(batchSize)
                .ToListAsync(cancellationToken);

            if (candidateIds.Count == 0)
                return [];

            await db.OutboxMessages
                .Where(m => candidateIds.Contains(m.Id)
                            && m.ProcessedOnUtc == null
                            && !m.IsDeadLettered
                            && (m.LockedUntilUtc == null || m.LockedUntilUtc < now))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.LockedBy, _workerId)
                    .SetProperty(m => m.LockedUntilUtc, lockUntil),
                    cancellationToken);

            return await db.OutboxMessages
                .AsNoTracking()
                .Where(m => m.LockedBy == _workerId && m.ProcessedOnUtc == null)
                .OrderBy(m => m.OccurredOnUtc)
                .ToListAsync(cancellationToken);
        }

        // InMemory provider serialization lock keyed by database name / context hash
        var lockKey = db.Database.ProviderName + ":" + db.Model.GetHashCode();
        var sem = InMemoryLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(cancellationToken);
        try
        {
            var candidates = await db.OutboxMessages
                .Where(m => m.ProcessedOnUtc == null
                            && !m.IsDeadLettered
                            && (m.NextRetryAtUtc == null || m.NextRetryAtUtc <= now)
                            && (m.LockedUntilUtc == null || m.LockedUntilUtc < now))
                .OrderBy(m => m.OccurredOnUtc)
                .Take(batchSize)
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
                return [];

            foreach (var c in candidates)
            {
                c.LockedBy = _workerId;
                c.LockedUntilUtc = lockUntil;
            }

            await db.SaveChangesAsync(cancellationToken);
            return candidates;
        }
        finally
        {
            sem.Release();
        }
    }

    private async Task ReleaseUnprocessedLocksAsync(List<Guid> ids)
    {
        if (ids.Count == 0)
            return;

        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OutboxDbContext>();
            var locked = await db.OutboxMessages
                .Where(m => ids.Contains(m.Id) && m.LockedBy == _workerId && m.ProcessedOnUtc == null)
                .ToListAsync(CancellationToken.None);

            if (locked.Count == 0)
                return;

            foreach (var item in locked)
            {
                item.LockedBy = null;
                item.LockedUntilUtc = null;
            }

            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed releasing outbox locks on cancellation.");
        }
    }
}

