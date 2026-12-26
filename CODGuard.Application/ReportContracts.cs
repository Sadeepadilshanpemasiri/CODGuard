namespace CODGuard.Application;

public enum ReportKind
{
    OrderSummary, DailySales, MonthlySales, CourierSettlement, OutstandingCod, OverdueSettlements,
    ReconciliationDiscrepancies, CourierInquiry, ReturnLosses, ProductProfitability, InventoryMovements,
    Expenses, OperatingProfit, CustomerHistory
}

public sealed record ReportRequest(ReportKind Kind, FinancePeriod Period, long? CourierId=null, long? CustomerId=null);
public sealed record ReportColumn(string Label,bool Sum=false,bool Money=false);
public sealed record ReportLabel(string Text);
public sealed record BusinessReport(ReportRequest Request,IReadOnlyList<ReportColumn> Columns,IReadOnlyList<object?[]> Rows)
{
    public decimal? Total(int index)=>Columns[index].Sum ? Rows.Sum(row=>Convert.ToDecimal(row[index])) : null;
}
