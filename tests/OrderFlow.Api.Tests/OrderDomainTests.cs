using OrderFlow.Api.Domain;

namespace OrderFlow.Api.Tests;

public sealed class OrderDomainTests
{
    private static readonly DateTimeOffset InitialTime =
        new(2026, 7, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Order_follows_the_happy_path()
    {
        var order = CreateOrder();

        var started = order.Start(InitialTime.AddMinutes(1));
        var completed = started.Value!.Complete(InitialTime.AddMinutes(2));

        Assert.True(started.IsSuccess);
        Assert.True(completed.IsSuccess);
        Assert.Equal(OrderStatus.Completed, completed.Value!.Status);
        Assert.Equal(3, completed.Value.Version);
        Assert.Equal(InitialTime.AddMinutes(2), completed.Value.CompletedAt);
    }

    [Fact]
    public void Received_order_cannot_be_completed()
    {
        var result = CreateOrder().Complete(InitialTime.AddMinutes(1));

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_order_state", result.Error!.Code);
    }

    [Fact]
    public void Completed_order_cannot_be_cancelled()
    {
        var completed = CreateOrder()
            .Start(InitialTime.AddMinutes(1))
            .Value!
            .Complete(InitialTime.AddMinutes(2))
            .Value!;

        var result = completed.Cancel(
            "Customer changed their mind.",
            InitialTime.AddMinutes(3));

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_order_state", result.Error!.Code);
    }

    private static Order CreateOrder() =>
        Order.Create(
            "OPS-1001",
            "Northwind Traders",
            "Prepare the expedited warehouse dispatch.",
            OrderPriority.High,
            InitialTime);
}

