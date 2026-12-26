using CODGuard.Core;

namespace CODGuard.Application;

public sealed record FinancePeriod(DateTime From,DateTime To)
{
    public bool Contains(DateTime? date) => date.HasValue && date.Value.Date>=From.Date && date.Value.Date<=To.Date;
    public void Validate()
    {
        if(From==default||To==default||From.Date>To.Date||To.Date==DateTime.MaxValue.Date)
            throw new ArgumentException("Select a valid inclusive date range.");
    }
}
public sealed record ExpenseInput(long Id,DateTime Date,string Category,string Notes,long AmountMinor,string Reference,
    long? OrderId,long? ShipmentId,bool Paid,bool CoversRecordedCost,string AttachmentName,byte[]? Attachment,string Reason,DateTime? PaidDate=null);
public sealed record ExpenseRow(long Id,DateTime Date,string Category,string Notes,long AmountMinor,string Reference,
    long? OrderId,long? ShipmentId,bool Paid,bool CoversRecordedCost,string AttachmentName,bool Voided,DateTime? PaidDate=null);
public sealed record FinanceOrderChoice(long Id,string Number,string Channel,string Status)
{
    public string Label=>$"{Number} | {Status}";
}
public sealed record ReturnInspectionInput(long ProductId,int Sellable,int Damaged,int Lost,int Pending,int Unsellable);
public sealed record ReturnInspectionRow(long ProductId,string Product,int Quantity,long UnitCostMinor,
    int Sellable,int Damaged,int Lost,int Pending,int Unsellable,bool Known);
public sealed record ReturnInput(long ShipmentId,DateTime Date,string Reason,string Tracking,long ForwardMinor,long ReturnMinor,
    long PackagingMinor,long RefundMinor,long RepairMinor,string Assessment,string DisputeNotes,IReadOnlyList<ReturnInspectionInput> Inspections,string AuditReason,DateTime? RefundDate=null);
public sealed record ReturnDetail(long ShipmentId,string Tracking,string Status,DateTime? Date,string Reason,string ReturnTracking,
    long ForwardMinor,long ReturnMinor,long CodFeeMinor,long PackagingMinor,long RefundMinor,long RepairMinor,string Assessment,string DisputeNotes,
    IReadOnlyList<ReturnInspectionRow> Inspections,long? PotentialSaleMinor,DateTime? RefundDate=null)
{
    public long RecoveredMinor=>Inspections.Where(x=>x.Known).Sum(x=>x.Sellable*x.UnitCostMinor);
    public long WrittenOffMinor=>Inspections.Where(x=>x.Known).Sum(x=>(x.Lost+x.Unsellable)*x.UnitCostMinor);
    public long PendingMinor=>Inspections.Sum(x=>(x.Known?x.Pending+x.Damaged:x.Quantity)*x.UnitCostMinor);
    public bool InventoryKnown=>Inspections.Count>0&&Inspections.All(x=>x.Known);
    public long DirectCashCostsMinor=>checked(ForwardMinor+ReturnMinor+CodFeeMinor+PackagingMinor+RepairMinor);
    public long LossMinor=>FinanceRules.ReturnLoss(checked(ForwardMinor+CodFeeMinor),ReturnMinor,PackagingMinor,RepairMinor,WrittenOffMinor);
}
public sealed record FinanceTransaction(DateTime Date,string Kind,string Reference,long? OrderId,long? ShipmentId,
    long RevenueMinor=0,long CostMinor=0,long CourierMinor=0,long ReturnLossMinor=0,long ExpenseMinor=0,long CashInMinor=0,long CashOutMinor=0,long OrderValueMinor=0)
{
    public long OperatingMinor=>checked(RevenueMinor-CostMinor-CourierMinor-ReturnLossMinor-ExpenseMinor);
}
public sealed record FinanceTrend(DateTime Date,long RevenueMinor,long GrossMinor,long OperatingMinor);
public sealed record ProductFinance(string Product,string Sku,int Units,long RevenueMinor,long CostMinor,long ContributionMinor);
public sealed record ChannelFinance(string Channel,int Completed,long RevenueMinor,long ContributionMinor,long LinkedAdsMinor,long LinkedAdRevenueMinor)
{
    public decimal? LinkedRevenuePerAdSpend=>LinkedAdsMinor>0?(decimal)LinkedAdRevenueMinor/LinkedAdsMinor:null;
}
public sealed record CourierFinance(string Courier,int Dispatched,int Delivered,int Returns,decimal? AverageDeliveryDays,
    decimal? AverageSettlementDays,long OutstandingMinor,long CostsMinor,long? ReportedDiscrepancyMinor)
{
    public decimal? SuccessRate=>Dispatched>0?(decimal)Delivered/Dispatched:null;
    public decimal? ReturnRate=>Dispatched>0?(decimal)Returns/Dispatched:null;
}
public sealed record FinanceInsight(string Title,string Evidence,string Action);
public sealed record FinanceSummary(long OrderValueMinor,long CompletedSalesMinor,long SalesRefundsMinor,long DiscountsMinor,long DeliveryRevenueMinor,
    long CogsMinor,long CourierMinor,long ReturnLossMinor,long AdvertisingMinor,long OperatingExpensesMinor,long CashInMinor,long CashOutMinor,
    long OutstandingMinor,long RefundsMinor,int Completed,int Dispatched,int Returned,int MissingDates,int PendingInspectionUnits,
    long ReturnForwardMinor,long ReturnFeeMinor,long ReturnCodFeeMinor,long PackagingMinor,long RepairMinor,long WriteOffMinor,long RecoveredMinor,long PendingInventoryMinor)
{
    public long NetSalesMinor=>CompletedSalesMinor-SalesRefundsMinor;
    public long GrossMinor=>NetSalesMinor-CogsMinor;
    public long OperatingMinor=>GrossMinor-CourierMinor-ReturnLossMinor-OperatingExpensesMinor;
    public long RecordedCashMovementMinor=>CashInMinor-CashOutMinor;
    public decimal? AverageOrderMinor=>Completed>0?(decimal)CompletedSalesMinor/Completed:null;
    public decimal? ReturnRate=>Dispatched>0?(decimal)Returned/Dispatched:null;
}
public sealed record FinanceReport(FinancePeriod Period,FinanceSummary Summary,IReadOnlyList<FinanceTransaction> Transactions,
    IReadOnlyList<FinanceTrend> Trend,IReadOnlyList<ProductFinance> Products,IReadOnlyList<ChannelFinance> Channels,
    IReadOnlyList<CourierFinance> Couriers,RecoveryResult Recovery,IReadOnlyList<ReturnDetail> Returns,IReadOnlyList<FinanceInsight> Insights);
