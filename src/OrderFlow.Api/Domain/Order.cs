namespace OrderFlow.Api.Domain;

public sealed record Order
{
    public required Guid Id { get; init; }

    public required string ExternalReference { get; init; }

    public required string CustomerName { get; init; }

    public required string Description { get; init; }

    public required OrderPriority Priority { get; init; }

    public required OrderStatus Status { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }

    public string? CancellationReason { get; init; }

    public long Version { get; init; }

    public static Order Create(
        string externalReference,
        string customerName,
        string description,
        OrderPriority priority,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            ExternalReference = externalReference.Trim(),
            CustomerName = customerName.Trim(),
            Description = description.Trim(),
            Priority = priority,
            Status = OrderStatus.Received,
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1
        };

    public DomainResult<Order> Start(DateTimeOffset now)
    {
        if (Status is not OrderStatus.Received)
        {
            return DomainResult<Order>.Failure(
                "invalid_order_state",
                $"Only received orders can start processing; the current state is {Status}.");
        }

        return DomainResult<Order>.Success(this with
        {
            Status = OrderStatus.Processing,
            UpdatedAt = now,
            Version = Version + 1
        });
    }

    public DomainResult<Order> Complete(DateTimeOffset now)
    {
        if (Status is not OrderStatus.Processing)
        {
            return DomainResult<Order>.Failure(
                "invalid_order_state",
                $"Only processing orders can be completed; the current state is {Status}.");
        }

        return DomainResult<Order>.Success(this with
        {
            Status = OrderStatus.Completed,
            UpdatedAt = now,
            CompletedAt = now,
            Version = Version + 1
        });
    }

    public DomainResult<Order> Cancel(string reason, DateTimeOffset now)
    {
        if (Status is OrderStatus.Completed or OrderStatus.Cancelled)
        {
            return DomainResult<Order>.Failure(
                "invalid_order_state",
                $"Orders in the {Status} state cannot be cancelled.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return DomainResult<Order>.Failure(
                "cancellation_reason_required",
                "A cancellation reason is required.");
        }

        return DomainResult<Order>.Success(this with
        {
            Status = OrderStatus.Cancelled,
            CancellationReason = reason.Trim(),
            UpdatedAt = now,
            Version = Version + 1
        });
    }
}

