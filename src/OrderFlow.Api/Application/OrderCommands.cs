using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Application;

public sealed record CreateOrderCommand(
    string? ExternalReference,
    string? CustomerName,
    string? Description,
    OrderPriority Priority);

