using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public BusinessReport Report(ReportRequest request)
    {
        var period=request.Period;period.Validate();
        static ReportColumn MoneyColumn(string label)=>new(label,true,true);
        static decimal Lkr(long amount)=>Money.FromMinorUnits(amount);
        BusinessReport Create(ReportColumn[] columns,IEnumerable<object?[]> rows)=>new(request,columns,rows.ToList());
        if(request.Kind is ReportKind.DailySales or ReportKind.MonthlySales or ReportKind.ReturnLosses or ReportKind.ProductProfitability or ReportKind.OperatingProfit)
        {
            var finance=Finance(period);
            if(request.Kind==ReportKind.ReturnLosses)
                return Create([new("Tracking"),new("Date"),MoneyColumn("Forward courier"),MoneyColumn("Return courier"),MoneyColumn("COD fee"),
                    MoneyColumn("Packaging"),MoneyColumn("Repair"),MoneyColumn("Write-off"),MoneyColumn("Recovered"),MoneyColumn("Loss"),MoneyColumn("Refund")],
                    finance.Returns.Select(x=>new object?[]{x.Tracking,x.Date,Lkr(x.ForwardMinor),Lkr(x.ReturnMinor),Lkr(x.CodFeeMinor),Lkr(x.PackagingMinor),
                        Lkr(x.RepairMinor),Lkr(x.WrittenOffMinor),Lkr(x.RecoveredMinor),Lkr(x.LossMinor),Lkr(x.RefundMinor)}));
            if(request.Kind==ReportKind.ProductProfitability)
                return Create([new("SKU"),new("Product"),new("Units",true),MoneyColumn("Net sales"),MoneyColumn("COGS"),MoneyColumn("Contribution")],
                    finance.Products.Select(x=>new object?[]{x.Sku,x.Product,x.Units,Lkr(x.RevenueMinor),Lkr(x.CostMinor),Lkr(x.ContributionMinor)}));
            if(request.Kind==ReportKind.OperatingProfit)
                return Create([new("Date"),new("Type"),new("Reference"),MoneyColumn("Net sales"),MoneyColumn("COGS"),MoneyColumn("Courier"),MoneyColumn("Return loss"),
                    MoneyColumn("Expense"),MoneyColumn("Operating profit")],finance.Transactions.Where(x=>x.Kind=="Completed sale"||x.RevenueMinor!=0||x.CostMinor!=0||
                    x.CourierMinor!=0||x.ReturnLossMinor!=0||x.ExpenseMinor!=0).Select(x=>new object?[]{x.Date,new ReportLabel(x.Kind),x.Reference,Lkr(x.RevenueMinor),Lkr(x.CostMinor),
                    Lkr(x.CourierMinor),Lkr(x.ReturnLossMinor),Lkr(x.ExpenseMinor),Lkr(x.OperatingMinor)}));
            var groups=finance.Transactions.Where(x=>x.Kind=="Completed sale"||x.RevenueMinor!=0)
                .GroupBy(x=>request.Kind==ReportKind.MonthlySales ? new DateTime(x.Date.Year,x.Date.Month,1) : x.Date.Date).OrderBy(g=>g.Key);
            return Create([new(request.Kind==ReportKind.MonthlySales?"Month":"Date"),new("Completed",true),MoneyColumn("Completed sales"),MoneyColumn("Sales refunds"),MoneyColumn("Net sales"),MoneyColumn("COGS"),MoneyColumn("Gross profit")],
                groups.Select(g=>new object?[]{g.Key,g.Count(x=>x.Kind=="Completed sale"),Lkr(g.Where(x=>x.Kind=="Completed sale").Sum(x=>x.RevenueMinor)),
                    Lkr(-g.Where(x=>x.RevenueMinor<0).Sum(x=>x.RevenueMinor)),Lkr(g.Sum(x=>x.RevenueMinor)),Lkr(g.Sum(x=>x.CostMinor)),Lkr(g.Sum(x=>x.RevenueMinor-x.CostMinor))}));
        }
        if(request.Kind==ReportKind.Expenses)
            return Create([new("Date"),new("Category"),new("Notes"),new("Reference"),new("Paid date"),new("Recorded cost payment"),new("Reversed"),MoneyColumn("Active amount")],
                ExpenseRows(period).Select(e=>new object?[]{e.Date,new ReportLabel(e.Category),e.Notes,e.Reference,e.PaidDate,e.CoversRecordedCost,e.Voided,Lkr(e.Voided?0:e.AmountMinor)}));
        using var db=Open();
        using var snapshot=db.Database.BeginTransaction();
        if(request.Kind is ReportKind.OrderSummary or ReportKind.CustomerHistory)
        {
            if(request.Kind==ReportKind.CustomerHistory && request.CustomerId is null)throw new ArgumentException("Select a customer.");
            var orders=db.Orders.AsNoTracking().Where(o=>o.OrderDate>=period.From.Date&&o.OrderDate<period.To.Date.AddDays(1));
            if(request.CustomerId is long customer)orders=orders.Where(o=>o.CustomerId==customer);
            var sums=db.OrderItems.AsNoTracking().Where(l=>orders.Any(o=>o.Id==l.OrderId)).GroupBy(l=>l.OrderId)
                .Select(g=>new{g.Key,Subtotal=g.Sum(l=>l.Quantity*l.UnitPriceMinor)}).ToDictionary(x=>x.Key,x=>x.Subtotal);
            return Create([new("Date"),new("Order"),new("Customer"),new("Channel"),new("Status"),MoneyColumn("Subtotal"),MoneyColumn("Discount"),
                MoneyColumn("Delivery"),MoneyColumn("Order value"),MoneyColumn("Advance")],orders.OrderBy(x=>x.OrderDate).ThenBy(x=>x.Id).AsEnumerable().Select(o=>
                new object?[]{o.OrderDate,o.OrderNumber,o.CustomerName,new ReportLabel(o.Channel),new ReportLabel(o.Status),sums.ContainsKey(o.Id)?Lkr(sums[o.Id]):null,Lkr(o.DiscountMinor),
                    Lkr(o.DeliveryChargeMinor),sums.ContainsKey(o.Id)?Lkr(sums[o.Id]-o.DiscountMinor+o.DeliveryChargeMinor):null,Lkr(o.AdvanceMinor)}));
        }
        if(request.Kind==ReportKind.InventoryMovements)
        {
            var rows=(from m in db.InventoryTransactions.AsNoTracking() join p in db.Products.AsNoTracking() on m.ProductId equals p.Id
                orderby m.CreatedUtc,m.Id select new{m,p.Sku,p.Name}).AsEnumerable().Where(x=>period.Contains(ReconciliationRules.LocalDate(x.m.CreatedUtc)));
            return Create([new("Date"),new("SKU"),new("Product"),new("Reason"),new("Quantity"),new("Stock delta",true),new("Reserved delta",true)],
                rows.Select(x=>new object?[]{ReconciliationRules.LocalDate(x.m.CreatedUtc),x.Sku,x.Name,new ReportLabel(x.m.Reason),x.m.Quantity,x.m.StockDelta,x.m.ReservedDelta}));
        }
        if(request.Kind==ReportKind.ReconciliationDiscrepancies)
        {
            var rows=(from r in db.StatementRecords.AsNoTracking() join b in db.StatementBatches.AsNoTracking() on r.StatementBatchId equals b.Id
                join c in db.CourierCompanies.AsNoTracking() on b.CourierCompanyId equals c.Id
                where (request.CourierId==null||c.Id==request.CourierId)&&(r.State!="Approved"||r.RequiresReview)
                orderby b.Id,r.SourceRow select new{r,b.ImportedUtc,Courier=c.Name}).AsEnumerable()
                .Where(x=>period.Contains(x.r.SettlementDate??x.r.DeliveryDate??ReconciliationRules.LocalDate(x.ImportedUtc)));
            return Create([new("Date"),new("Courier"),new("Tracking"),new("Source row"),new("State"),new("Match"),new("Review"),new("Reported row",false,true)],
                rows.Select(x=>new object?[]{x.r.SettlementDate??x.r.DeliveryDate??ReconciliationRules.LocalDate(x.ImportedUtc),x.Courier,
                    string.IsNullOrWhiteSpace(x.r.Tracking)?x.r.Waybill:x.r.Tracking,x.r.SourceRow,new ReportLabel(x.r.State),new ReportLabel(x.r.MatchKind),
                    string.Join(" ",new[]{x.r.MatchReason,x.r.ValidationError}.Where(s=>s.Length>0)),x.r.NetMinor is long n?Lkr(n):null}));
        }
        if(request.Kind==ReportKind.CourierInquiry && request.CourierId is null) throw new ArgumentException("Select one courier for a payment inquiry.");
        var balances=Recovery(db,new(CourierId:request.CourierId,From:period.From,To:period.To)).Rows;
        var selected=balances.Where(x=>request.Kind switch
        {
            ReportKind.OutstandingCod=>x.OutstandingMinor>0,
            ReportKind.OverdueSettlements=>x.OverdueDays>0,
            ReportKind.CourierInquiry=>x.OutstandingMinor>0||x.RequiresInvestigation||x.ExcessMinor>0,
            ReportKind.CourierSettlement=>true,
            _=>throw new ArgumentException("Unknown report.")
        });
        return Create([new("Delivered"),new("Due"),new("Courier"),new("Tracking"),MoneyColumn("Expected"),MoneyColumn("Reported"),
            MoneyColumn("Confirmed"),MoneyColumn("Outstanding"),new("Days overdue"),new("Review")],selected.Select(x=>new object?[]{
                x.DeliveredDate,x.DueDate,x.Courier,x.Tracking,Lkr(x.ExpectedMinor),Lkr(x.ReportedMinor),Lkr(x.ConfirmedMinor),
                Lkr(x.OutstandingMinor),x.OverdueDays,request.Kind==ReportKind.CourierInquiry?"Payment requires verification. "+x.Discrepancies:x.Discrepancies}));
    }
}
