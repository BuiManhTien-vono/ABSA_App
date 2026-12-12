using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.SharedKernel.Events;

/// <summary>
/// Hợp đồng chung cho mọi sự kiện tích hợp liên Module (Integration Event).
/// Đảm bảo các Module giao tiếp lỏng (Loose-coupling) mà không cần tham chiếu trực tiếp nhau.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }
    DateTimeOffset OccurredOnUtc { get; }
    Guid TenantId => TenantConstants.DefaultTenantId;
}

/// <summary>
/// Bộ xử lý sự kiện tích hợp tại các Module lắng nghe.
/// </summary>
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken = default);
}

/// <summary>
/// Giao diện Bus sự kiện trong bộ nhớ (In-Memory Event Bus) dùng cho kiến trúc Modular Monolith.
/// </summary>
public interface IInMemoryEventBus
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent;

    async Task PublishManyAsync<TEvent>(IEnumerable<TEvent> integrationEvents, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        foreach (var ev in integrationEvents)
            await PublishAsync(ev, cancellationToken);
    }
}

/// <summary>
/// REQ-REM-02: Cho phép gom thao tác DbContext của Module + lưu OutboxMessages vào cùng 1 DbTransaction / SqlConnection.
/// </summary>
public interface IOutboxTransactionRunner
{
    Task ExecuteAsync(object dbContext, Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default);
}

