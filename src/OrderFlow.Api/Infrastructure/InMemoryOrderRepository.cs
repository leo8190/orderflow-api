using OrderFlow.Api.Application;
using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Infrastructure;

public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Order> _orders = [];
    private readonly Dictionary<string, IdempotencyRecord> _idempotencyRecords =
        new(StringComparer.Ordinal);

    public ValueTask<IdempotentCreateRepositoryResult> CreateIdempotentAsync(
        Order order,
        string idempotencyKey,
        string requestFingerprint,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_idempotencyRecords.TryGetValue(idempotencyKey, out var existing))
            {
                if (!StringComparer.Ordinal.Equals(
                        existing.RequestFingerprint,
                        requestFingerprint))
                {
                    return ValueTask.FromResult(
                        new IdempotentCreateRepositoryResult(
                            IdempotentCreateOutcome.KeyConflict,
                            null));
                }

                return ValueTask.FromResult(
                    new IdempotentCreateRepositoryResult(
                        IdempotentCreateOutcome.Replayed,
                        _orders[existing.OrderId]));
            }

            _orders.Add(order.Id, order);
            _idempotencyRecords.Add(
                idempotencyKey,
                new IdempotencyRecord(requestFingerprint, order.Id));

            return ValueTask.FromResult(
                new IdempotentCreateRepositoryResult(
                    IdempotentCreateOutcome.Created,
                    order));
        }
    }

    public ValueTask<Order?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return ValueTask.FromResult(_orders.GetValueOrDefault(id));
        }
    }

    public ValueTask<IReadOnlyCollection<Order>> ListAsync(
        OrderStatus? status,
        OrderPriority? priority,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var orders = Filter(status, priority)
                .OrderByDescending(order => order.Priority)
                .ThenBy(order => order.CreatedAt)
                .Skip(skip)
                .Take(take)
                .ToArray();

            return ValueTask.FromResult<IReadOnlyCollection<Order>>(orders);
        }
    }

    public ValueTask<int> CountAsync(
        OrderStatus? status,
        OrderPriority? priority,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return ValueTask.FromResult(Filter(status, priority).Count());
        }
    }

    public ValueTask<UpdateRepositoryResult> TryUpdateAsync(
        Order order,
        long expectedVersion,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (!_orders.TryGetValue(order.Id, out var current))
            {
                return ValueTask.FromResult(
                    new UpdateRepositoryResult(UpdateOutcome.NotFound, null));
            }

            if (current.Version != expectedVersion)
            {
                return ValueTask.FromResult(
                    new UpdateRepositoryResult(
                        UpdateOutcome.VersionConflict,
                        current));
            }

            _orders[order.Id] = order;

            return ValueTask.FromResult(
                new UpdateRepositoryResult(UpdateOutcome.Updated, order));
        }
    }

    private IEnumerable<Order> Filter(
        OrderStatus? status,
        OrderPriority? priority) =>
        _orders.Values.Where(
            order =>
                (!status.HasValue || order.Status == status.Value) &&
                (!priority.HasValue || order.Priority == priority.Value));

    private sealed record IdempotencyRecord(
        string RequestFingerprint,
        Guid OrderId);
}

