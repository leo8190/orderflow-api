using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Api.Application;

namespace OrderFlow.Api.Infrastructure;

public sealed class OrderRepositoryHealthCheck(IOrderRepository repository)
    : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var count = await repository.CountAsync(
            status: null,
            priority: null,
            cancellationToken);

        return HealthCheckResult.Healthy(
            "The order store is reachable.",
            new Dictionary<string, object>
            {
                ["orders"] = count
            });
    }
}

