namespace CODGuard.Core;

public sealed class BusinessProfile
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string Name { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
}

public sealed class User
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string DisplayName { get; set; } = "";
    public long BusinessProfileId { get; set; }
}

public sealed class Setting
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long BusinessProfileId { get; set; }
    public string Language { get; set; } = "";
    public string Theme { get; set; } = "";
    public string Currency { get; set; } = "";
    public string TimeZone { get; set; } = "";
    public string BackupPath { get; set; } = "";
}

public sealed class Customer
{
    public string NormalizedPhone { get; set; } = "";
    public string AlternatePhone { get; set; } = "";
    public string NormalizedAlternatePhone { get; set; } = "";
    public string District { get; set; } = "";
    public string City { get; set; } = "";
    public string Notes { get; set; } = "";
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
}

public sealed class Product
{
    public string Category { get; set; } = "";
    public string Variant { get; set; } = "";
    public string Supplier { get; set; } = "";
    public int ReorderLevel { get; set; }
    public bool Active { get; set; } = true;
    public byte[]? Image { get; set; }
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public long UnitCostMinor { get; set; }
    public long UnitPriceMinor { get; set; }
}

public sealed class InventoryTransaction
{
    public int StockDelta { get; set; }
    public int ReservedDelta { get; set; }
    public long? OrderId { get; set; }
    public long? ShipmentId { get; set; }
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long ProductId { get; set; }
    public int Quantity { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class Order
{
    public DateTime OrderDate { get; set; } = DateTime.UtcNow.Date;
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string DeliveryAddress { get; set; } = "";
    public string District { get; set; } = "";
    public string City { get; set; } = "";
    public string Channel { get; set; } = "Other";
    public string PaymentMethod { get; set; } = "COD";
    public long DiscountMinor { get; set; }
    public long DeliveryChargeMinor { get; set; }
    public long ActualCourierChargeMinor { get; set; }
    public long AdvanceMinor { get; set; }
    public string Notes { get; set; } = "";
    public string ImportReference { get; set; } = "";
    public bool Managed { get; set; }
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long CustomerId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string Status { get; set; } = "";
}

public sealed class OrderItem
{
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Variant { get; set; } = "";
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long OrderId { get; set; }
    public long ProductId { get; set; }
    public int Quantity { get; set; }
    public long UnitPriceMinor { get; set; }
    public long UnitCostMinor { get; set; }
}

public sealed class CourierCompany
{
    public bool DeductDeliveryFee { get; set; } = true;
    public bool DeductReturnFee { get; set; } = true;
    public bool DeductCodFee { get; set; } = true;
    public long SettlementToleranceMinor { get; set; }
    public long DeliveryChargeMinor { get; set; }
    public long ReturnChargeMinor { get; set; }
    public long CodFeeMinor { get; set; }
    public int SettlementDays { get; set; }
    public string Notes { get; set; } = "";
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string Name { get; set; } = "";
    public string Contact { get; set; } = "";
}

public sealed class CourierRateRule
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long CourierCompanyId { get; set; }
    public string Region { get; set; } = "";
    public long FeeMinor { get; set; }
}

public sealed class Shipment
{
    public bool DeductDeliveryFee { get; set; } = true;
    public bool DeductReturnFee { get; set; } = true;
    public bool DeductCodFee { get; set; } = true;
    public string SettlementStatus { get; set; } = "Not Due";
    public long DeliveryChargeMinor { get; set; }
    public long ReturnChargeMinor { get; set; }
    public long CodFeeMinor { get; set; }
    public DateTime? DispatchedUtc { get; set; }
    public DateTime? DeliveredUtc { get; set; }
    public DateTime? ReturnedUtc { get; set; }
    public DateTime? SettlementDueUtc { get; set; }
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long OrderId { get; set; }
    public long CourierCompanyId { get; set; }
    public string TrackingNumber { get; set; } = "";
    public string Status { get; set; } = "";
    public long CodAmountMinor { get; set; }
}

public sealed class ReconciliationBatch
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long CourierCompanyId { get; set; }
    public string Reference { get; set; } = "";
}

public sealed class ReconciliationRecord
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long ReconciliationBatchId { get; set; }
    public long ShipmentId { get; set; }
    public long ReportedCodMinor { get; set; }
    public long ReportedFeeMinor { get; set; }
}

public sealed class SettlementPayment
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long CourierCompanyId { get; set; }
    public string Reference { get; set; } = "";
    public long AmountMinor { get; set; }
}

public sealed class SettlementAllocation
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long SettlementPaymentId { get; set; }
    public long ShipmentId { get; set; }
    public long AmountMinor { get; set; }
}

public sealed class ParcelReturn
{
    public DateTime? ReturnDate { get; set; }
    public string ReturnTracking { get; set; } = "";
    public long? ForwardFeeMinor { get; set; }
    public long PackagingMinor { get; set; }
    public long RefundMinor { get; set; }
    public DateTime? RefundDate { get; set; }
    public long RepairMinor { get; set; }
    public string DamageAssessment { get; set; } = "";
    public string DisputeNotes { get; set; } = "";
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public long ShipmentId { get; set; }
    public string Reason { get; set; } = "";
    public long ReturnFeeMinor { get; set; }
}

public sealed class Expense
{
    public DateTime? ExpenseDate { get; set; }
    public long? OrderId { get; set; }
    public long? ShipmentId { get; set; }
    public string Reference { get; set; } = "";
    public bool Paid { get; set; }
    public DateTime? PaidDate { get; set; }
    public bool CoversRecordedCost { get; set; }
    public string AttachmentName { get; set; } = "";
    public byte[]? Attachment { get; set; }
    public bool Voided { get; set; }
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public long AmountMinor { get; set; }
}

public sealed class AuditLog
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string Event { get; set; } = "";
    public string EntityType { get; set; } = "";
    public long EntityId { get; set; }
}

public sealed class SchemaVersion
{
    public long Id { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public int Version { get; set; }
}

