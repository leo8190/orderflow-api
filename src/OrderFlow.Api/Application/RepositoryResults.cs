using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Application;

public enum IdempotentCreateOutcome
{
    Created,
    Replayed,
    KeyConflict
}

public sealed record IdempotentCreateRepositoryResult(
    IdempotentCreateOutcome Outcome,
    Order? Order);

public enum UpdateOutcome
{
    Updated,
    NotFound,
    VersionConflict
}

public sealed record UpdateRepositoryResult(
    UpdateOutcome Outcome,
    Order? Order);

