using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public FinanceReport Finance(FinancePeriod period)
    {
        period.Validate();
        using var db=Open();
        using var snapshot=db.Database.BeginTransaction();
        var orders=db.Orders.AsNoTracking().ToList().ToDictionary(x=>x.Id);
        var items=db.OrderItems.AsNoTracking().ToList().ToLookup(x=>x.OrderId);
        var shipments=db.Shipments.AsNoTracking().ToList();
        var byOrder=shipments.ToLookup(x=>x.OrderId);
        var couriers=db.CourierCompanies.AsNoTracking().ToDictionary(x=>x.Id,x=>x.Name);
        var expenses=db.Expenses.AsNoTracking().Where(x=>!x.Voided).Select(x=>new ExpenseRow(x.Id,x.ExpenseDate!.Value,x.Category,
            x.Description,x.AmountMinor,x.Reference,x.OrderId,x.ShipmentId,x.Paid,x.CoversRecordedCost,x.AttachmentName,x.Voided,x.PaidDate)).ToList();
        var bank=ActiveReceipts(db).AsNoTracking().ToList();
        var receiptDates=bank.ToDictionary(x=>x.Id,x=>x.ReceiptDate);
        var allocations=ActiveAllocations(db).AsNoTracking().ToList().ToLookup(x=>x.ShipmentId);
        var corrections=db.ExpectedAdjustments.AsNoTracking().ToList().ToLookup(x=>x.ShipmentId);
        var reported=db.StatementRecords.AsNoTracking().Where(x=>x.State=="Approved"&&x.MatchedShipmentId!=null&&x.StatementType!=ReconciliationRules.Collection)
            .ToList().ToLookup(x=>x.MatchedShipmentId!.Value);
        var recovery=Recovery(db,new(From:period.From,To:period.To));
        var returnRecords=db.Returns.AsNoTracking().ToList().GroupBy(x=>x.ShipmentId).ToDictionary(g=>g.Key,g=>g.MaxBy(x=>x.Id)!);
        var returnLines=db.ShipmentLines.AsNoTracking().Where(x=>db.Shipments.Any(s=>s.Id==x.ShipmentId&&s.Status=="Returned")).ToList().ToLookup(x=>x.ShipmentId);
        var inspections=db.ReturnLineInspections.AsNoTracking().ToList().ToLookup(x=>x.ShipmentId);
        var returnMoves=db.InventoryTransactions.AsNoTracking().Where(x=>x.ShipmentId!=null&&(x.Reason=="Restocked Return"||x.Reason=="Damaged Return"))
            .ToList().ToLookup(x=>x.ShipmentId!.Value);
        var returns=shipments.Where(s=>s.Status=="Returned").Select(s=>BuildReturnDetail(s,returnRecords.GetValueOrDefault(s.Id),orders[s.OrderId],
            items[s.OrderId].ToList(),returnLines[s.Id].ToList(),inspections[s.Id].ToDictionary(i=>i.ProductId),returnMoves[s.Id].ToList())).ToDictionary(x=>x.ShipmentId);
        var transactions=new List<FinanceTransaction>();
        var completedOrders=new HashSet<long>();
        var completedDates=new Dictionary<long,DateTime>();
        var orderValue=0L;var completedSales=0L;var discounts=0L;var deliveryRevenue=0L;
        int missing=0;
        static DateTime? Local(DateTime? utc)=>utc.HasValue?ReconciliationRules.LocalDate(utc.Value):null;
        long Value(Order o)=>checked(items[o.Id].Sum(i=>i.UnitPriceMinor*i.Quantity)-o.DiscountMinor+o.DeliveryChargeMinor);
        foreach(var o in orders.Values)
        {
            var lines=items[o.Id].ToList();
            if(period.Contains(o.OrderDate)&&o.Status!="Cancelled"&&lines.Count>0)
            {
                orderValue+=Value(o);
                transactions.Add(new(o.OrderDate.Date,"Order value",o.OrderNumber,o.Id,null,OrderValueMinor:Value(o)));
            }
            if(period.Contains(o.OrderDate)&&o.AdvanceMinor>0)
                transactions.Add(new(o.OrderDate.Date,"Recorded customer advance",o.OrderNumber,o.Id,null,CashInMinor:o.AdvanceMinor));
            if(o.Status!="Delivered")continue;
            var delivered=byOrder[o.Id].Where(s=>s.Status is "Delivered" or "Return In Transit"&&s.DeliveredUtc.HasValue).Select(s=>Local(s.DeliveredUtc)!.Value).ToList();
            if(delivered.Count==0||lines.Count==0){missing++;continue;}
            var date=delivered.Max();completedDates[o.Id]=date;
            if(!period.Contains(date))continue;
            completedOrders.Add(o.Id);var total=Value(o);completedSales+=total;discounts+=o.DiscountMinor;deliveryRevenue+=o.DeliveryChargeMinor;
            transactions.Add(new(date,"Completed sale",o.OrderNumber,o.Id,null,RevenueMinor:total,CostMinor:lines.Sum(x=>x.UnitCostMinor*x.Quantity)));
        }
        long returnForward=0,returnFees=0,returnCodFees=0,packaging=0,repair=0,writeOff=0,recovered=0,pendingValue=0,refunds=0;
        int pendingUnits=0;
        foreach(var s in shipments)
        {
            if(s.Status is "Delivered" or "Return In Transit"&&period.Contains(Local(s.DeliveredUtc)))
            {
                var cost=s.DeliveryChargeMinor+(s.CodAmountMinor>0?s.CodFeeMinor:0);
                transactions.Add(new(Local(s.DeliveredUtc)!.Value,"Delivered courier expense",s.TrackingNumber,s.OrderId,s.Id,CourierMinor:cost));
            }
            if(s.Status!="Returned")continue;
            var r=returns[s.Id];
            if(r.RefundMinor>0&&period.Contains(r.RefundDate??r.Date))
            {
                refunds+=r.RefundMinor;
                transactions.Add(new((r.RefundDate??r.Date)!.Value,"Return refund",s.TrackingNumber,s.OrderId,s.Id,CashOutMinor:r.RefundMinor));
            }
            if(!r.Date.HasValue){missing++;continue;}
            if(!period.Contains(r.Date))continue;
            returnForward+=r.ForwardMinor;returnFees+=r.ReturnMinor;returnCodFees+=r.CodFeeMinor;packaging+=r.PackagingMinor;repair+=r.RepairMinor;
            writeOff+=r.WrittenOffMinor;recovered+=r.RecoveredMinor;pendingValue+=r.PendingMinor;
            pendingUnits+=r.Inspections.Sum(x=>x.Known?x.Pending+x.Damaged:x.Quantity);
            if(!r.InventoryKnown)missing++;
            transactions.Add(new(r.Date.Value,"Return loss",s.TrackingNumber,s.OrderId,s.Id,ReturnLossMinor:r.LossMinor));
        }
        long salesRefunds=0,advertising=0,otherExpenses=0;
        foreach(var e in expenses)
        {
            var isRefund=e.Category=="Customer refund";
            var saleRefund=isRefund&&e.OrderId is long oid&&completedDates.ContainsKey(oid);
            var reference=$"Expense #{e.Id} · {e.Notes}";
            var paymentDate=(e.PaidDate??e.Date).Date;
            if(isRefund&&e.Paid&&period.Contains(paymentDate))
            {
                if(saleRefund)salesRefunds+=e.AmountMinor;
                refunds+=e.AmountMinor;
                transactions.Add(new(paymentDate,e.Category,reference,e.OrderId,e.ShipmentId,RevenueMinor:saleRefund?-e.AmountMinor:0,CashOutMinor:e.AmountMinor));
            }
            else if(!isRefund)
            {
                if(period.Contains(e.Date)&&!e.CoversRecordedCost)
                {
                    if(FinanceRules.Advertising(e.Category))advertising+=e.AmountMinor;
                    otherExpenses+=e.AmountMinor;
                    transactions.Add(new(e.Date.Date,e.Category,reference,e.OrderId,e.ShipmentId,ExpenseMinor:e.AmountMinor));
                }
                if(e.Paid&&period.Contains(paymentDate))
                    transactions.Add(new(paymentDate,"Expense payment",reference,e.OrderId,e.ShipmentId,CashOutMinor:e.AmountMinor));
            }
        }
        foreach(var b in bank.Where(x=>period.Contains(x.ReceiptDate)))
            transactions.Add(new(b.ReceiptDate.Date,"Confirmed bank receipt",b.Reference,null,null,CashInMinor:b.AmountMinor));
        var cohort=shipments.Where(s=>period.Contains(Local(s.DispatchedUtc))).ToList();
        // Aggregations share the same current-ledger snapshot and inclusive calendar boundaries.
        var summary=new FinanceSummary(orderValue,completedSales,salesRefunds,discounts,deliveryRevenue,transactions.Sum(x=>x.CostMinor),
            transactions.Sum(x=>x.CourierMinor),transactions.Sum(x=>x.ReturnLossMinor),advertising,otherExpenses,
            transactions.Sum(x=>x.CashInMinor),transactions.Sum(x=>x.CashOutMinor),recovery.Totals.OutstandingMinor,refunds,
            completedOrders.Count,cohort.Count,cohort.Count(x=>x.Status=="Returned"),missing,pendingUnits,returnForward,returnFees,returnCodFees,packaging,repair,writeOff,recovered,pendingValue);

        var productAmounts=new Dictionary<long,(string Name,string Sku,int Units,long Revenue,long Cost,long Contribution)>();
        foreach(var group in transactions.Where(t=>t.OrderId.HasValue&&(t.Kind=="Completed sale"||t.RevenueMinor!=0||t.CostMinor!=0||t.CourierMinor!=0||t.ReturnLossMinor!=0||t.ExpenseMinor!=0)).GroupBy(t=>t.OrderId!.Value))
        {
            var lines=items[group.Key].OrderBy(x=>x.Id).ToList();if(lines.Count==0)continue;
            var weights=lines.Select(x=>checked(x.UnitPriceMinor*x.Quantity)).ToArray();
            if(weights.Sum()==0)weights=lines.Select(x=>(long)x.Quantity).ToArray();
            var totalWeight=weights.Sum();if(totalWeight<=0)continue;
            var inventoryLoss=group.Where(t=>t.Kind=="Return loss"&&t.ShipmentId.HasValue).SelectMany(t=>returns[t.ShipmentId!.Value].Inspections)
                .Where(x=>x.Known).GroupBy(x=>x.ProductId).ToDictionary(g=>g.Key,g=>g.Sum(x=>(x.Lost+x.Unsellable)*x.UnitCostMinor));
            var orderRevenue=group.Sum(t=>t.RevenueMinor);var attributable=group.Sum(t=>t.CourierMinor+t.ReturnLossMinor+t.ExpenseMinor)-inventoryLoss.Values.Sum();
            var remainingRevenue=orderRevenue;var remainingExpense=attributable;
            for(int i=0;i<lines.Count;i++)
            {
                var line=lines[i];var revenue=i==lines.Count-1?remainingRevenue:(long)decimal.Truncate((decimal)orderRevenue*weights[i]/totalWeight);
                var costAllocation=i==lines.Count-1?remainingExpense:(long)decimal.Truncate((decimal)attributable*weights[i]/totalWeight);
                remainingRevenue-=revenue;remainingExpense-=costAllocation;
                var units=completedOrders.Contains(group.Key)?line.Quantity:0;var cost=units*line.UnitCostMinor;
                var previous=productAmounts.GetValueOrDefault(line.ProductId);
                productAmounts[line.ProductId]=(line.ProductName,line.Sku,previous.Units+units,previous.Revenue+revenue,previous.Cost+cost,
                    previous.Contribution+revenue-cost-costAllocation-inventoryLoss.GetValueOrDefault(line.ProductId));
            }
        }
        var products=productAmounts.Values.Select(p=>new ProductFinance(p.Name,p.Sku,p.Units,p.Revenue,p.Cost,p.Contribution)).OrderByDescending(x=>x.Units).ThenBy(x=>x.Product).ToList();
        var channels=transactions.Where(t=>t.OrderId.HasValue).GroupBy(t=>orders[t.OrderId!.Value].Channel).Select(g=>
        {
            var channelOrders=g.Select(x=>x.OrderId!.Value).Distinct().ToHashSet();
            var ads=expenses.Where(e=>period.Contains(e.Date)&&FinanceRules.Advertising(e.Category)&&e.OrderId is long id&&channelOrders.Contains(id)&&completedOrders.Contains(id)).ToList();
            return new ChannelFinance(g.Key,channelOrders.Count(completedOrders.Contains),g.Sum(x=>x.RevenueMinor),g.Sum(x=>x.OperatingMinor),
                ads.Sum(x=>x.AmountMinor),ads.Select(x=>x.OrderId!.Value).Distinct().Sum(id=>Value(orders[id])));
        }).OrderByDescending(x=>x.RevenueMinor).ToList();
        var courierRows=new List<CourierFinance>();
        foreach(var c in couriers)
        {
            var dispatched=cohort.Where(s=>s.CourierCompanyId==c.Key).ToList();
            var delivered=dispatched.Where(s=>s.Status=="Delivered").ToList();
            var deliveryDays=delivered.Where(s=>s.DeliveredUtc.HasValue&&s.DispatchedUtc.HasValue&&s.DeliveredUtc>=s.DispatchedUtc)
                .Select(s=>(decimal)(s.DeliveredUtc!.Value-s.DispatchedUtc!.Value).TotalDays).ToList();
            var settlementDays=new List<decimal>();
            foreach(var s in delivered.Where(s=>s.DeliveredUtc.HasValue))
            {
                var expected=ReconciliationRules.Expected(s,corrections[s.Id].Sum(x=>x.AmountMinor)).NetMinor;
                if(expected<=0)continue;
                long cumulative=0;
                foreach(var a in allocations[s.Id].OrderBy(x=>receiptDates[x.BankReceiptId]).ThenBy(x=>x.Id))
                {
                    cumulative+=a.AmountMinor;
                    if(cumulative<expected)continue;
                    var days=(receiptDates[a.BankReceiptId].Date-Local(s.DeliveredUtc)!.Value).Days;
                    if(days>=0)settlementDays.Add(days);
                    break;
                }
            }
            var balances=recovery.Rows.Where(r=>r.CourierId==c.Key).ToList();
            var cost=shipments.Where(s=>s.CourierCompanyId==c.Key).Sum(s=>
                s.Status is "Delivered" or "Return In Transit"&&period.Contains(Local(s.DeliveredUtc))?s.DeliveryChargeMinor+(s.CodAmountMinor>0?s.CodFeeMinor:0):
                returns.TryGetValue(s.Id,out var ret)&&period.Contains(ret.Date)?ret.ForwardMinor+ret.ReturnMinor+ret.CodFeeMinor:0);
            var reportedBalances=balances.Where(r=>reported[r.ShipmentId].Any()).ToList();
            long? discrepancy=reportedBalances.Count>0?reportedBalances.Sum(r=>(long)Math.Abs((decimal)r.ReportedMinor-r.ExpectedMinor)):null;
            if(dispatched.Count>0||balances.Count>0||cost>0)
                courierRows.Add(new(c.Value,dispatched.Count,delivered.Count,dispatched.Count(s=>s.Status=="Returned"),deliveryDays.Count>0?deliveryDays.Average():null,
                    settlementDays.Count>0?settlementDays.Average():null,balances.Sum(r=>r.OutstandingMinor),cost,discrepancy));
        }
        var daysInPeriod=(period.To.Date-period.From.Date).Days;
        DateTime Bucket(DateTime date)=>daysInPeriod>3653?new DateTime(date.Year,1,1):daysInPeriod>92?new DateTime(date.Year,date.Month,1):date.Date;
        var trend=new List<FinanceTrend>();
        if(transactions.Any(t=>t.Kind=="Completed sale"||t.RevenueMinor!=0||t.CostMinor!=0||t.CourierMinor!=0||t.ReturnLossMinor!=0||t.ExpenseMinor!=0))
        {
            var buckets=transactions.ToLookup(t=>Bucket(t.Date));
            var last=Bucket(period.To);
            for(var date=Bucket(period.From);;date=daysInPeriod>3653?date.AddYears(1):daysInPeriod>92?date.AddMonths(1):date.AddDays(1))
            {
                var group=buckets[date];trend.Add(new(date,group.Sum(t=>t.RevenueMinor),group.Sum(t=>t.RevenueMinor-t.CostMinor),group.Sum(t=>t.OperatingMinor)));
                if(date>=last)break;
            }
        }
        var previousEnd=period.From.Date.AddDays(-1);
        var previousStart=previousEnd.AddDays(-Math.Min(daysInPeriod,(previousEnd-DateTime.MinValue).Days));
        var previousLoss=returns.Values.Where(r=>r.Date>=previousStart&&r.Date<=previousEnd).Sum(r=>r.LossMinor);
        var insights=new List<FinanceInsight>();
        string Amount(long minor)=>Money.FromMinorUnits(minor).ToString("N2");
        var range=$"{period.From:yyyy-MM-dd} to {period.To:yyyy-MM-dd}";
        if(summary.ReturnLossMinor>previousLoss)
            insights.Add(new("Recorded return-related loss increased",$"{range}: LKR {Amount(summary.ReturnLossMinor)}; {previousStart:yyyy-MM-dd} to {previousEnd:yyyy-MM-dd}: LKR {Amount(previousLoss)}.","Review return reasons and courier costs."));
        foreach(var r in recovery.Rows.Where(r=>r.OverdueDays>0).Take(10))
            insights.Add(new("Overdue settlement",$"{r.Tracking} · {r.Courier} · {r.OverdueDays} days overdue · LKR {Amount(r.OutstandingMinor)} · {range}","Verify payment in Money recovery."));
        foreach(var p in products.Where(p=>p.ContributionMinor<0).OrderBy(p=>p.ContributionMinor).Take(10))
            insights.Add(new("Negative recorded contribution",$"{p.Product} · LKR {Amount(p.ContributionMinor)} · {range}","Review pricing, returns and linked costs."));
        if(pendingUnits>0)insights.Add(new("Inventory inspection or disposition pending",$"{pendingUnits} units · LKR {Amount(pendingValue)} saved cost exposure · {range}","Inspect or assess repairability in Returns before restocking or writing off."));
        foreach(var r in recovery.Rows.Where(r=>r.Discrepancies.Contains("Unexpected deductions",StringComparison.Ordinal)).Take(10))
            insights.Add(new("Deductions require verification",$"{r.Tracking} · review LKR {Amount(r.InvestigationMinor)} · {range}","Review the original courier statement."));
        if(missing>0)insights.Add(new("Incomplete historical records",$"{missing} undated or unverified sale/return records; dated figures use available recorded data.","Review historical dates and inspection evidence."));
        snapshot.Commit();
        return new(period,summary,transactions.OrderByDescending(x=>x.Date).ThenBy(x=>x.Reference).ToList(),trend,products,channels,courierRows,recovery,
            returns.Values.Where(x=>period.Contains(x.Date)).ToList(),insights);
    }
}
