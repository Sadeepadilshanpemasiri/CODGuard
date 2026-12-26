using CODGuard.Core;

namespace CODGuard.Application;

public sealed record CustomerInput(long Id, string Name, string Phone, string AlternatePhone, string Address,
    string District, string City, string Notes);
public sealed record CustomerAddressInput(long Id, long CustomerId, string Label, string Address, string District, string City);
public sealed record ReturnQualityLine(long ProductId, int Restocked, int Damaged);
public sealed record ProductInput(long Id, string Sku, string Name, string Category, string Variant, string Supplier,
    decimal Cost, decimal Price, int ReorderLevel, bool Active, byte[]? Image);
public sealed record CourierInput(long Id, string Name, string Contact, decimal DeliveryCharge, decimal ReturnCharge,
    decimal CodFee, int SettlementDays, string Notes);
public sealed record DraftLine(long ProductId, int Quantity, decimal Price, long ExistingLineId = 0);
public sealed record OrderDraft(long Id, DateTime Date, long CustomerId, string Name, string Phone, string Address,
    string District, string City, string Channel, string PaymentMethod, decimal Discount, decimal Delivery,
    decimal ActualCourierCharge, decimal Advance, string Notes, IReadOnlyList<DraftLine> Lines, string ImportReference = "");
public sealed record StockRow(long ProductId, string Sku, string Name, int OnHand, int Reserved, int ReorderLevel)
{
    public int Available => OnHand - Reserved;
    public bool LowStock => Available <= ReorderLevel;
}
public sealed record OrderRow(long Id, string Number, DateTime Date, string Customer, string Phone, string Channel,
    string Status, string Courier, decimal Total, decimal Cod, string ShipmentStatus, string SettlementStatus);
public sealed record OrderFilter(string Search = "", DateTime? From = null, DateTime? To = null,
    long? CourierId = null, string Status = "", string Channel = "", int Page = 0);
public sealed record OrderPage(IReadOnlyList<OrderRow> Rows, int Count);
public sealed record OrderDetail(Order Order, IReadOnlyList<OrderItem> Lines, IReadOnlyList<Shipment> Shipments,
    IReadOnlyList<StatusHistory> History, OrderTotals Totals);
public sealed record CustomerHistory(IReadOnlyList<OrderRow> Orders, int Delivered, int Returned, decimal Balance)
{
    public string Alert => Returned > 0 ? $"{Returned} returned order(s) in this business's records. Review order history." : "";
}
public sealed record ImportTable(IReadOnlyList<string> Headers, IReadOnlyList<ImportRow> Rows);
public sealed record ImportRow(int Number, IReadOnlyList<string> Values, string Error = "");
public sealed record ImportResult(int Row, string Reference, bool Accepted, string Message);
public sealed record ImportSummary(IReadOnlyList<ImportResult> Results)
{
    public int Accepted => Results.Count(x => x.Accepted);
    public int Rejected => Results.Count - Accepted;
}
public sealed record OperationsSummary(int Drafts, int PendingDispatch, int Delivered, int LowStock);

