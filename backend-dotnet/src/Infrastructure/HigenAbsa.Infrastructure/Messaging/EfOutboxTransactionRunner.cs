using System.Data.Common;
using HigenAbsa.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HigenAbsa.Infrastructure.Messaging;

internal static class AmbientOutboxTransaction
{
    internal sealed record TxState(DbConnection Connection, DbTransaction Transaction);
    private static readonly AsyncLocal<TxState?> CurrentState = new();

    public static TxState? Current => CurrentState.Value;

    public static IDisposable Use(DbConnection connection, DbTransaction transaction)
    {
        var previous = CurrentState.Value;
        CurrentState.Value = new TxState(connection, transaction);
        return new Restore(previous);
    }

    private sealed class Restore(TxState? previous) : IDisposable
    {
        public void Dispose() => CurrentState.Value = previous;
    }
}

/// <summary>
/// REQ-REM-02: Mở DbTransaction trên Module DbContext (tôn trọng SqlServerRetryingExecutionStrategy)
/// và gắn kết DbConnection/DbTransaction vào AsyncLocal để TransactionalOutboxEventBus commit chung 1 giao dịch nguyên tử.
/// </summary>
public sealed class EfOutboxTransactionRunner(MessagingOptions? options = null) : IOutboxTransactionRunner
{
    public async Task ExecuteAsync(
        object dbContext, Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
    {
        if (options?.UseOutbox != true ||
            dbContext is not DbContext efDb ||
            !efDb.Database.IsRelational() ||
            efDb.Database.CurrentTransaction != null)
        {
            await operation(cancellationToken);
            return;
        }

        var strategy = efDb.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await efDb.Database.BeginTransactionAsync(cancellationToken);
            using var _ = AmbientOutboxTransaction.Use(efDb.Database.GetDbConnection(), tx.GetDbTransaction());
            await operation(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }
}
