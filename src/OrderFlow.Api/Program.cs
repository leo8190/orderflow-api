using System.Diagnostics;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OrderFlow.Api.Application;
using OrderFlow.Api.Endpoints;
using OrderFlow.Api.Health;
using OrderFlow.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(
    options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();
builder.Services.AddSingleton<OrderService>();
builder.Services
    .AddHealthChecks()
    .AddCheck<OrderRepositoryHealthCheck>(
        "order_store",
        tags: ["ready"]);

var app = builder.Build();

app.UseExceptionHandler();
app.Use(
    async (context, next) =>
    {
        var correlationId =
            Activity.Current?.TraceId.ToString() ??
            context.TraceIdentifier;

        context.Response.Headers["X-Correlation-ID"] = correlationId;
        await next(context);
    });

app.MapGet(
        "/",
        () => Results.Ok(
            new
            {
                service = "OrderFlow API",
                version = "v1",
                openApi = "/openapi/v1.json",
                health = new
                {
                    live = "/health/live",
                    ready = "/health/ready"
                }
            }))
    .WithName("ServiceInfo")
    .WithTags("Service");

app.MapOpenApi();
app.MapOrderEndpoints();

app.MapHealthChecks(
        "/health/live",
        new HealthCheckOptions
        {
            Predicate = static _ => false,
            ResponseWriter = HealthResponseWriter.WriteAsync
        })
    .ExcludeFromDescription();

app.MapHealthChecks(
        "/health/ready",
        new HealthCheckOptions
        {
            Predicate = static check => check.Tags.Contains("ready"),
            ResponseWriter = HealthResponseWriter.WriteAsync
        })
    .ExcludeFromDescription();

app.Run();

public partial class Program;

