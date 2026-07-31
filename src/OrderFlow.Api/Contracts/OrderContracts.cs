using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Contracts;

public sealed record CreateOrderRequest(
    string? ExternalReference,
    string? CustomerName,
    string? Description,
    OrderPriority Priority);

public sealed record CancelOrderRequest(string? Reason);

public sealed record OrderResponse(
    Guid Id,
    string ExternalReference,
    string CustomerName,
    string Description,
    OrderPriority Priority,
    OrderStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    string? CancellationReason,
    long Version)
{
    public static OrderResponse FromDomain(Order order) =>
        new(
            order.Id,
            order.ExternalReference,
            order.CustomerName,
            order.Description,
            order.Priority,
            order.Status,
            order.CreatedAt,
            order.UpdatedAt,
            order.CompletedAt,
            order.CancellationReason,
            order.Version);
}

public sealed record OrderListResponse(
    IReadOnlyCollection<OrderResponse> Items,
    int Page,
    int PageSize,
    int Total,
    int TotalPages);

