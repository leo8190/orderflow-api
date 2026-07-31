using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Application;

public enum ApplicationErrorType
{
    Validation,
    NotFound,
    Conflict
}

public sealed record ApplicationError(
    ApplicationErrorType Type,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

public sealed record ApplicationResult<T>(T? Value, ApplicationError? Error)
    where T : class
{
    public bool IsSuccess => Error is null;

    public static ApplicationResult<T> Success(T value) => new(value, null);

    public static ApplicationResult<T> Failure(ApplicationError error) => new(null, error);
}

public sealed record CreateOrderResult(
    Order? Order,
    bool Replayed,
    ApplicationError? Error)
{
    public bool IsSuccess => Error is null;
}

public sealed record PagedOrders(
    IReadOnlyCollection<Order> Items,
    int Page,
    int PageSize,
    int Total);

