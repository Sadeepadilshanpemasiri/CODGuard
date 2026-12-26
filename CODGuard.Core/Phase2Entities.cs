namespace CODGuard.Core;

public sealed class StatusHistory
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long? ShipmentId { get; set; }
    public string Kind { get; set; } = "";
    public string Previous { get; set; } = "";
    public string Current { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ShipmentLine
{
    public long Id { get; set; }
    public long ShipmentId { get; set; }
    public long OrderItemId { get; set; }
    public int Quantity { get; set; }
}

public sealed class CustomerAddress
{
    public long Id { get; set; }
    public long CustomerId { get; set; }
    public string Label { get; set; } = "";
    public string Address { get; set; } = "";
    public string District { get; set; } = "";
    public string City { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

