using Microsoft.AspNetCore.Mvc;
using OrderFlow.Api.Application;
using OrderFlow.Api.Contracts;
using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints
            .MapGroup("/api/v1/orders")
            .WithTags("Orders");

        group
            .MapPost("/", CreateAsync)
            .WithName("CreateOrder")
            .WithSummary("Create an order exactly once for an idempotency key.")
            .Accepts<CreateOrderRequest>("application/json")
            .Produces<OrderResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapGet("/", ListAsync)
            .WithName("ListOrders")
            .WithSummary("List the operational queue with optional filters.")
            .Produces<OrderListResponse>()
            .ProducesValidationProblem();

        group
            .MapGet("/{id:guid}", GetByIdAsync)
            .WithName("GetOrder")
            .WithSummary("Get one order by its identifier.")
            .Produces<OrderResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPost("/{id:guid}/start", StartAsync)
            .WithName("StartOrder")
            .WithSummary("Move a received order into processing.")
            .Produces<OrderResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost("/{id:guid}/complete", CompleteAsync)
            .WithName("CompleteOrder")
            .WithSummary("Complete an order that is being processed.")
            .Produces<OrderResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost("/{id:guid}/cancel", CancelAsync)
            .WithName("CancelOrder")
            .WithSummary("Cancel an active order and record the reason.")
            .Accepts<CancelOrderRequest>("application/json")
            .Produces<OrderResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        CreateOrderRequest request,
        HttpContext httpContext,
        [FromServices] OrderService service,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = httpContext.Request
            .Headers["Idempotency-Key"]
            .FirstOrDefault();

        var result = await service.CreateAsync(
            new CreateOrderCommand(
                request.ExternalReference,
                request.CustomerName,
                request.Description,
                request.Priority),
            idempotencyKey,
            cancellationToken);

        if (!result.IsSuccess)
        {
            return ToProblem(result.Error!);
        }

        var response = OrderResponse.FromDomain(result.Order!);
        httpContext.Response.Headers["Idempotency-Replayed"] =
            result.Replayed ? "true" : "false";

        return Results.Created($"/api/v1/orders/{response.Id}", response);
    }

    private static async Task<IResult> ListAsync(
        [FromQuery] OrderStatus? status,
        [FromQuery] OrderPriority? priority,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] OrderService service,
        CancellationToken cancellationToken)
    {
        var effectivePage = page ?? 1;
        var effectivePageSize = pageSize ?? 20;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (effectivePage < 1)
        {
            errors["page"] = ["Page must be greater than or equal to 1."];
        }

        if (effectivePageSize is < 1 or > 100)
        {
            errors["pageSize"] = ["Page size must be between 1 and 100."];
        }

        if (effectivePage >= 1 &&
            effectivePageSize is >= 1 and <= 100 &&
            (long)(effectivePage - 1) * effectivePageSize > int.MaxValue)
        {
            errors["page"] = ["Page is outside the supported range."];
        }

        if (errors.Count > 0)
        {
            return ValidationProblem(errors);
        }

        var result = await service.ListAsync(
            status,
            priority,
            effectivePage,
            effectivePageSize,
            cancellationToken);

        var totalPages = result.Total == 0
            ? 0
            : (int)Math.Ceiling(result.Total / (double)result.PageSize);

        return Results.Ok(
            new OrderListResponse(
                result.Items.Select(OrderResponse.FromDomain).ToArray(),
                result.Page,
                result.PageSize,
                result.Total,
                totalPages));
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        [FromServices] OrderService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(OrderResponse.FromDomain(result.Value!))
            : ToProblem(result.Error!);
    }

    private static async Task<IResult> StartAsync(
        Guid id,
        [FromServices] OrderService service,
        CancellationToken cancellationToken)
    {
        var result = await service.StartAsync(id, cancellationToken);
        return ToOrderResult(result);
    }

    private static async Task<IResult> CompleteAsync(
        Guid id,
        [FromServices] OrderService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CompleteAsync(id, cancellationToken);
        return ToOrderResult(result);
    }

    private static async Task<IResult> CancelAsync(
        Guid id,
        CancelOrderRequest request,
        [FromServices] OrderService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CancelAsync(
            id,
            request.Reason,
            cancellationToken);

        return ToOrderResult(result);
    }

    private static IResult ToOrderResult(ApplicationResult<Order> result) =>
        result.IsSuccess
            ? Results.Ok(OrderResponse.FromDomain(result.Value!))
            : ToProblem(result.Error!);

    private static IResult ToProblem(ApplicationError error) =>
        error.Type switch
        {
            ApplicationErrorType.Validation =>
                ValidationProblem(error.ValidationErrors!),
            ApplicationErrorType.NotFound =>
                Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Order not found",
                    detail: error.Message,
                    type: $"urn:orderflow:problem:{error.Code}",
                    extensions: ProblemExtensions(error.Code)),
            ApplicationErrorType.Conflict =>
                Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Order conflict",
                    detail: error.Message,
                    type: $"urn:orderflow:problem:{error.Code}",
                    extensions: ProblemExtensions(error.Code)),
            _ => throw new InvalidOperationException(
                $"Unsupported application error type: {error.Type}.")
        };

    private static IResult ValidationProblem(
        IReadOnlyDictionary<string, string[]> errors) =>
        Results.ValidationProblem(
            new Dictionary<string, string[]>(errors, StringComparer.Ordinal),
            title: "Request validation failed",
            type: "urn:orderflow:problem:validation_failed",
            extensions: ProblemExtensions("validation_failed"));

    private static Dictionary<string, object?> ProblemExtensions(string code) =>
        new()
        {
            ["code"] = code
        };
}
