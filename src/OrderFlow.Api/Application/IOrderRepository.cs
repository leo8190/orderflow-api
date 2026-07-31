using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Application;

public interface IOrderRepository
{
    ValueTask<IdempotentCreateRepositoryResult> CreateIdempotentAsync(
        Order order,
        string idempotencyKey,
        string requestFingerprint,
        CancellationToken cancellationToken);

    ValueTask<Order?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    ValueTask<IReadOnlyCollection<Order>> ListAsync(
        OrderStatus? status,
        OrderPriority? priority,
        int skip,
        int take,
        CancellationToken cancellationToken);

    ValueTask<int> CountAsync(
        OrderStatus? status,
        OrderPriority? priority,
        CancellationToken cancellationToken);

    ValueTask<UpdateRepositoryResult> TryUpdateAsync(
        Order order,
        long expectedVersion,
        CancellationToken cancellationToken);
}

