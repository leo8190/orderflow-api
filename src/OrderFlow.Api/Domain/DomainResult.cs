namespace OrderFlow.Api.Domain;

public sealed record DomainError(string Code, string Message);

public sealed record DomainResult<T>(T? Value, DomainError? Error)
    where T : class
{
    public bool IsSuccess => Error is null;

    public static DomainResult<T> Success(T value) => new(value, null);

    public static DomainResult<T> Failure(string code, string message) =>
        new(null, new DomainError(code, message));
}

