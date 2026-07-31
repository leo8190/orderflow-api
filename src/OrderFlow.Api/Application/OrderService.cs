using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Application;

public sealed class OrderService(
    IOrderRepository repository,
    TimeProvider timeProvider)
{
    private const int MaxOptimisticConcurrencyAttempts = 3;

    private static readonly Regex ExternalReferencePattern = new(
        "^[A-Za-z0-9][A-Za-z0-9._-]{2,63}$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    private static readonly Regex IdempotencyKeyPattern = new(
        "^[A-Za-z0-9][A-Za-z0-9._:-]{7,127}$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    public async ValueTask<CreateOrderResult> CreateAsync(
        CreateOrderCommand command,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var validationErrors = Validate(command, idempotencyKey);
        if (validationErrors.Count > 0)
        {
            return new CreateOrderResult(
                null,
                false,
                new ApplicationError(
                    ApplicationErrorType.Validation,
                    "validation_failed",
                    "One or more validation errors occurred.",
                    validationErrors));
        }

        var normalizedCommand = command with
        {
            ExternalReference = command.ExternalReference!.Trim(),
            CustomerName = command.CustomerName!.Trim(),
            Description = command.Description!.Trim()
        };

        var order = Order.Create(
            normalizedCommand.ExternalReference,
            normalizedCommand.CustomerName,
            normalizedCommand.Description,
            normalizedCommand.Priority,
            timeProvider.GetUtcNow());

        var repositoryResult = await repository.CreateIdempotentAsync(
            order,
            idempotencyKey!,
            Fingerprint(normalizedCommand),
            cancellationToken);

        return repositoryResult.Outcome switch
        {
            IdempotentCreateOutcome.Created =>
                new CreateOrderResult(repositoryResult.Order, false, null),
            IdempotentCreateOutcome.Replayed =>
                new CreateOrderResult(repositoryResult.Order, true, null),
            IdempotentCreateOutcome.KeyConflict =>
                new CreateOrderResult(
                    null,
                    false,
                    new ApplicationError(
                        ApplicationErrorType.Conflict,
                        "idempotency_key_reused",
                        "The Idempotency-Key was already used with a different request body.")),
            _ => throw new InvalidOperationException(
                $"Unsupported create outcome: {repositoryResult.Outcome}.")
        };
    }

    public async ValueTask<ApplicationResult<Order>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var order = await repository.GetByIdAsync(id, cancellationToken);

        return order is null
            ? NotFound(id)
            : ApplicationResult<Order>.Success(order);
    }

    public async ValueTask<PagedOrders> ListAsync(
        OrderStatus? status,
        OrderPriority? priority,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var skip = checked((page - 1) * pageSize);

        var itemsTask = repository.ListAsync(
            status,
            priority,
            skip,
            pageSize,
            cancellationToken);

        var countTask = repository.CountAsync(
            status,
            priority,
            cancellationToken);

        var items = await itemsTask;
        var total = await countTask;

        return new PagedOrders(items, page, pageSize, total);
    }

    public ValueTask<ApplicationResult<Order>> StartAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        TransitionAsync(id, static (order, now) => order.Start(now), cancellationToken);

    public ValueTask<ApplicationResult<Order>> CompleteAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        TransitionAsync(id, static (order, now) => order.Complete(now), cancellationToken);

    public ValueTask<ApplicationResult<Order>> CancelAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 250)
        {
            var errors = new Dictionary<string, string[]>
            {
                ["reason"] =
                [
                    "Reason is required and must contain no more than 250 characters."
                ]
            };

            return ValueTask.FromResult(
                ApplicationResult<Order>.Failure(
                    new ApplicationError(
                        ApplicationErrorType.Validation,
                        "validation_failed",
                        "One or more validation errors occurred.",
                        errors)));
        }

        var normalizedReason = reason.Trim();
        return TransitionAsync(
            id,
            (order, now) => order.Cancel(normalizedReason, now),
            cancellationToken);
    }

    private async ValueTask<ApplicationResult<Order>> TransitionAsync(
        Guid id,
        Func<Order, DateTimeOffset, DomainResult<Order>> transition,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxOptimisticConcurrencyAttempts; attempt++)
        {
            var current = await repository.GetByIdAsync(id, cancellationToken);
            if (current is null)
            {
                return NotFound(id);
            }

            var transitionResult = transition(current, timeProvider.GetUtcNow());
            if (!transitionResult.IsSuccess)
            {
                return ApplicationResult<Order>.Failure(
                    new ApplicationError(
                        ApplicationErrorType.Conflict,
                        transitionResult.Error!.Code,
                        transitionResult.Error.Message));
            }

            var updateResult = await repository.TryUpdateAsync(
                transitionResult.Value!,
                current.Version,
                cancellationToken);

            if (updateResult.Outcome is UpdateOutcome.Updated)
            {
                return ApplicationResult<Order>.Success(updateResult.Order!);
            }

            if (updateResult.Outcome is UpdateOutcome.NotFound)
            {
                return NotFound(id);
            }
        }

        return ApplicationResult<Order>.Failure(
            new ApplicationError(
                ApplicationErrorType.Conflict,
                "concurrent_update",
                "The order changed concurrently. Retry the operation."));
    }

    private static ApplicationResult<Order> NotFound(Guid id) =>
        ApplicationResult<Order>.Failure(
            new ApplicationError(
                ApplicationErrorType.NotFound,
                "order_not_found",
                $"Order '{id}' was not found."));

    private static Dictionary<string, string[]> Validate(
        CreateOrderCommand command,
        string? idempotencyKey)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(command.ExternalReference) ||
            !ExternalReferencePattern.IsMatch(command.ExternalReference.Trim()))
        {
            errors["externalReference"] =
            [
                "External reference must be 3-64 characters and use letters, numbers, '.', '_' or '-'."
            ];
        }

        if (string.IsNullOrWhiteSpace(command.CustomerName) ||
            command.CustomerName.Trim().Length is < 2 or > 100)
        {
            errors["customerName"] =
            [
                "Customer name must contain between 2 and 100 characters."
            ];
        }

        if (string.IsNullOrWhiteSpace(command.Description) ||
            command.Description.Trim().Length is < 5 or > 500)
        {
            errors["description"] =
            [
                "Description must contain between 5 and 500 characters."
            ];
        }

        if (!Enum.IsDefined(command.Priority))
        {
            errors["priority"] = ["Priority must be Low, Normal, High or Critical."];
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey) ||
            !IdempotencyKeyPattern.IsMatch(idempotencyKey))
        {
            errors["Idempotency-Key"] =
            [
                "Idempotency-Key is required, must be 8-128 characters, and may use letters, numbers, '.', '_', ':' or '-'."
            ];
        }

        return errors;
    }

    private static string Fingerprint(CreateOrderCommand command)
    {
        var canonicalRequest = JsonSerializer.Serialize(new
        {
            command.ExternalReference,
            command.CustomerName,
            command.Description,
            Priority = command.Priority.ToString()
        });

        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));
    }
}

