namespace OrderFlow.Api.Domain;

public enum OrderPriority
{
    Low,
    Normal,
    High,
    Critical
}

public enum OrderStatus
{
    Received,
    Processing,
    Completed,
    Cancelled
}

