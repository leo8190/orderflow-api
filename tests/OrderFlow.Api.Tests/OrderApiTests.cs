using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace OrderFlow.Api.Tests;

public sealed class OrderApiTests(
    WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Repeating_the_same_request_replays_the_created_order()
    {
        var idempotencyKey = $"integration-{Guid.NewGuid():N}";
        var request = ValidRequest($"OPS-{Guid.NewGuid():N}");

        var firstResponse = await CreateAsync(idempotencyKey, request);
        var secondResponse = await CreateAsync(idempotencyKey, request);

        var firstOrder = await firstResponse.Content.ReadFromJsonAsync<OrderBody>();
        var secondOrder = await secondResponse.Content.ReadFromJsonAsync<OrderBody>();

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondResponse.StatusCode);
        Assert.NotNull(firstOrder);
        Assert.Equal(firstOrder.Id, secondOrder!.Id);
        Assert.Equal(
            "true",
            Assert.Single(
                secondResponse.Headers.GetValues("Idempotency-Replayed")));
    }

    [Fact]
    public async Task Reusing_a_key_for_another_request_returns_conflict()
    {
        var idempotencyKey = $"integration-{Guid.NewGuid():N}";

        var firstResponse = await CreateAsync(
            idempotencyKey,
            ValidRequest($"OPS-{Guid.NewGuid():N}"));

        var conflictingResponse = await CreateAsync(
            idempotencyKey,
            ValidRequest($"OPS-{Guid.NewGuid():N}"));

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflictingResponse.StatusCode);
    }

    [Fact]
    public async Task Order_can_move_from_received_to_processing_to_completed()
    {
        var createResponse = await CreateAsync(
            $"integration-{Guid.NewGuid():N}",
            ValidRequest($"OPS-{Guid.NewGuid():N}"));

        var created = await createResponse.Content.ReadFromJsonAsync<OrderBody>();

        var startResponse = await _client.PostAsync(
            $"/api/v1/orders/{created!.Id}/start",
            content: null);
        var started = await startResponse.Content.ReadFromJsonAsync<OrderBody>();

        var completeResponse = await _client.PostAsync(
            $"/api/v1/orders/{created.Id}/complete",
            content: null);
        var completed = await completeResponse.Content.ReadFromJsonAsync<OrderBody>();

        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        Assert.Equal("Processing", started!.Status);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);
        Assert.Equal("Completed", completed!.Status);
        Assert.Equal(3, completed.Version);
    }

    [Fact]
    public async Task Invalid_create_request_returns_validation_problem()
    {
        var invalidRequest = new
        {
            externalReference = "!",
            customerName = "",
            description = "bad",
            priority = "Normal"
        };

        var response = await CreateAsync(
            $"integration-{Guid.NewGuid():N}",
            invalidRequest);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Page_that_would_overflow_the_repository_offset_is_rejected()
    {
        var response = await _client.GetAsync(
            "/api/v1/orders/?page=2147483647&pageSize=100");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Configured_frontend_origin_can_preflight_write_requests()
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Options,
            "/api/v1/orders/");
        request.Headers.Add("Origin", "http://localhost:4200");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add(
            "Access-Control-Request-Headers",
            "content-type,idempotency-key");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            "http://localhost:4200",
            Assert.Single(
                response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains(
            "POST",
            response.Headers.GetValues("Access-Control-Allow-Methods"));
    }

    [Fact]
    public async Task Browser_clients_can_read_operational_response_headers()
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/orders/");
        request.Headers.Add("Origin", "http://localhost:4200");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "http://localhost:4200",
            Assert.Single(
                response.Headers.GetValues("Access-Control-Allow-Origin")));

        var exposedHeaders = string.Join(
            ',',
            response.Headers.GetValues("Access-Control-Expose-Headers"));

        Assert.Contains("Idempotency-Replayed", exposedHeaders);
        Assert.Contains("X-Correlation-ID", exposedHeaders);
    }

    [Fact]
    public async Task Unconfigured_origins_do_not_receive_cors_access()
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/orders/");
        request.Headers.Add("Origin", "https://untrusted.example");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_are_healthy(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> CreateAsync(
        string idempotencyKey,
        object body)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/orders/")
        {
            Content = JsonContent.Create(body)
        };

        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await _client.SendAsync(request);
    }

    private static object ValidRequest(string externalReference) =>
        new
        {
            externalReference,
            customerName = "Northwind Traders",
            description = "Prepare the expedited warehouse dispatch.",
            priority = "Critical"
        };

    private sealed record OrderBody(
        Guid Id,
        string Status,
        long Version);
}
