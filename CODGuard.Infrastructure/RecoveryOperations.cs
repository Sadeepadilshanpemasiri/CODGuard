using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public RecoveryResult Recovery(RecoveryFilter filter)
    {
        using var db=Open();
        using var snapshot=db.Database.BeginTransaction();
        var result=Recovery(db,filter);
        snapshot.Commit();
        return result;
    }
    private static RecoveryResult Recovery(GuardDbContext db,RecoveryFilter filter)
    {
        var asOf=(filter.AsOf??BusinessRules.BusinessDate).Date;
        var shipmentQuery=db.Shipments.AsNoTracking().AsQueryable();
        if(filter.CourierId is long courier)shipmentQuery=shipmentQuery.Where(s=>s.CourierCompanyId==courier);
        var shipments=shipmentQuery.ToList();
        var orderQuery=db.Orders.AsNoTracking().Where(o=>shipmentQuery.Any(s=>s.OrderId==o.Id));
        var orders=orderQuery.ToDictionary(x=>x.Id);
        // Group all monetary sources before iterating shipments. Reports and receipts never share a balance source.
        var subtotals=db.OrderItems.AsNoTracking().Where(x=>orderQuery.Any(o=>o.Id==x.OrderId)).GroupBy(x=>x.OrderId)
            .Select(g=>new{Id=g.Key,Subtotal=g.Sum(x=>x.UnitPriceMinor*x.Quantity)}).ToDictionary(x=>x.Id,x=>x.Subtotal);
        var couriers=db.CourierCompanies.AsNoTracking().ToDictionary(x=>x.Id);
        var approved=db.StatementRecords.AsNoTracking().Where(x=>x.State=="Approved"&&x.MatchedShipmentId!=null&&shipmentQuery.Any(s=>s.Id==x.MatchedShipmentId.Value)).ToList()
            .ToLookup(x=>x.MatchedShipmentId!.Value);
        var pending=db.StatementRecords.AsNoTracking().Where(x=>x.State=="Pending"&&x.ProposedShipmentId!=null&&shipmentQuery.Any(s=>s.Id==x.ProposedShipmentId.Value))
            .Select(x=>x.ProposedShipmentId!.Value).ToHashSet();
        var confirmed=ActiveAllocations(db).AsNoTracking().Where(x=>shipmentQuery.Any(s=>s.Id==x.ShipmentId)).GroupBy(x=>x.ShipmentId)
            .Select(g=>new{Id=g.Key,Amount=g.Sum(x=>x.AmountMinor)}).ToDictionary(x=>x.Id,x=>x.Amount);
        var corrections=db.ExpectedAdjustments.AsNoTracking().Where(x=>shipmentQuery.Any(s=>s.Id==x.ShipmentId)).GroupBy(x=>x.ShipmentId)
            .Select(g=>new{Id=g.Key,Amount=g.Sum(x=>x.AmountMinor)}).ToDictionary(x=>x.Id,x=>x.Amount);
        var legacy=db.SettlementAllocations.AsNoTracking().Where(x=>shipmentQuery.Any(s=>s.Id==x.ShipmentId)).GroupBy(x=>x.ShipmentId)
            .Select(g=>new{Id=g.Key,Amount=g.Sum(x=>x.AmountMinor)}).ToDictionary(x=>x.Id,x=>x.Amount);
        var rows=new List<RecoveryRow>();
        foreach(var s in shipments)
        {
            var reports=approved[s.Id].ToList();var paid=confirmed.GetValueOrDefault(s.Id);
            var old=legacy.GetValueOrDefault(s.Id);long adjusted=corrections.GetValueOrDefault(s.Id);
            if(s.Status!="Delivered"&&s.Status!="Returned"&&!(s.Status=="Return In Transit"&&s.DeliveredUtc.HasValue)&&reports.Count==0&&paid==0&&old==0&&!pending.Contains(s.Id))continue;
            var order=orders[s.OrderId];var c=couriers[s.CourierCompanyId];var e=ReconciliationRules.Expected(s,adjusted);
            var delivered=s.DeliveredUtc is DateTime dt?ReconciliationRules.LocalDate(dt):(DateTime?)null;
            var due=s.SettlementDueUtc is DateTime dueUtc?ReconciliationRules.LocalDate(dueUtc):delivered?.AddDays(c.SettlementDays);
            var reportPayments=reports.Where(r=>r.StatementType!=ReconciliationRules.Collection).ToList();
            long reported=reportPayments.Sum(r=>r.NetMinor??0);
            // Collection statements and repeated COD figures on installments are observations, not additive payments.
            var codValues=reports.Where(r=>r.CodMinor.HasValue).Select(r=>r.CodMinor!.Value).Distinct().ToList();
            long? reportedCod=codValues.Count==1?codValues[0]:null;
            long outstanding=Math.Max(0,e.NetMinor-paid),excess=Math.Max(0,paid-e.NetMinor);
            var status=ReconciliationRules.Status(s,e.NetMinor,paid);
            int overdue=outstanding>0&&due.HasValue?Math.Max(0,(asOf-due.Value.Date).Days):0;
            var messages=new List<string>();long investigation=0;
            bool requiresInvestigation=false;
            void Issue(string message,long amount=0)
            {
                messages.Add(message);
                requiresInvestigation=true;
                investigation=Math.Max(investigation,amount);
            }
            if(reportPayments.Count==0&&e.NetMinor>0)messages.Add("No approved remittance record; payment requires verification.");
            if(reportPayments.Count>0)
            {
                var reportDiff=Difference(e.NetMinor,reported);
                if(reportDiff>c.SettlementToleranceMinor)Issue(reported<e.NetMinor?"Reported short balance (installments may follow)":"Reported excess remittance",reportDiff);
                else messages.Add("Reported amount matches expected within tolerance.");
                var bankDiff=Difference(reported,paid);
                if(bankDiff>c.SettlementToleranceMinor)Issue("Reported vs bank-confirmed balance",bankDiff);
            }
            if(paid>0&&outstanding>0)
            {
                if(outstanding>c.SettlementToleranceMinor)Issue("Partially settled",outstanding);
                else messages.Add("Confirmed within tolerance; exact balance retained.");
            }
            if(excess>0)
            {
                if(excess>c.SettlementToleranceMinor)Issue("Confirmed excess payment",excess);
                else messages.Add("Confirmed excess within tolerance; exact balance retained.");
            }
            if(e.NetMinor>0&&outstanding==0)messages.Add("Confirmed settlement complete.");
            if(overdue>0)Issue("Overdue settlement requires verification",outstanding);
            if(e.NetMinor>0&&!due.HasValue)Issue("Settlement due date needs review",outstanding);
            if(codValues.Count>1)Issue("Conflicting reported COD observations",codValues.Max(v=>Difference(s.CodAmountMinor,v)));
            else if(reportedCod is long cod&&Difference(s.CodAmountMinor,cod)>c.SettlementToleranceMinor)Issue("Reported COD differs from saved COD",Difference(s.CodAmountMinor,cod));
            var unexpected=reports.Count==0?0:reports.Max(r=>StatementMatcher.UnexpectedFees(r,s,e,c.SettlementToleranceMinor));
            if(unexpected>c.SettlementToleranceMinor)Issue("Unexpected deductions require verification",unexpected);
            if(reports.Any(r=>r.DeliveryStatus.Length>0&&!string.Equals(r.DeliveryStatus,s.Status,StringComparison.OrdinalIgnoreCase)))
                Issue("Conflicting delivery status",Math.Max(outstanding,Difference(reported,paid)));
            if(pending.Contains(s.Id))messages.Add("Statement match awaiting approval.");
            if(old>0)Issue("Legacy recorded allocation lacks explicit bank confirmation",old);
            if(e.FeeLiabilityMinor>0)Issue("Fees exceed COD; review separately",e.FeeLiabilityMinor);
            if(!order.Managed)messages.Add("Historical shipment; verify fee terms and dates.");
            if(s.SettlementStatus=="Disputed")Issue("Payment requires verification (disputed)",outstanding);
            long? receivable=subtotals.TryGetValue(order.Id,out var subtotal)?checked(subtotal-order.DiscountMinor+order.DeliveryChargeMinor):null;
            var row=new RecoveryRow(s.Id,c.Id,c.Name,s.TrackingNumber,order.OrderNumber,s.Status,status,delivered,due,
                receivable,receivable.HasValue?order.AdvanceMinor:null,e.CodMinor,e.DeductedMinor,e.SeparateMinor,e.FeeLiabilityMinor,e.CorrectionMinor,e.NetMinor,
                reportedCod,reported,paid,old,outstanding,excess,overdue,investigation,string.Join(" · ",messages),requiresInvestigation);
            if(Matches(row,filter))rows.Add(row);
        }
        var receipts=ActiveReceipts(db).AsNoTracking().AsQueryable();
        if(filter.CourierId is long selectedCourier)receipts=receipts.Where(x=>x.CourierCompanyId==selectedCourier);
        var receiptTotal=receipts.Sum(x=>x.AmountMinor);
        var allocated=ActiveAllocations(db).Where(x=>receipts.Any(r=>r.Id==x.BankReceiptId)).Sum(x=>x.AmountMinor);
        // Pending unmatched/ambiguous amounts are reported separately; duplicates and rejected/reversed rows never enter totals.
        var unmatchedQuery=db.StatementRecords.AsNoTracking().Where(x=>x.State=="Pending"&&x.ProposedShipmentId==null&&x.StatementType!=ReconciliationRules.Collection&&x.NetMinor!=null);
        if(filter.CourierId is long cc)unmatchedQuery=unmatchedQuery.Where(x=>x.CourierCompanyId==cc);
        var unmatched=unmatchedQuery.AsEnumerable().Where(r=>
            (string.IsNullOrEmpty(filter.Status)||filter.Status=="Requires investigation")&&
            (!filter.MinimumOutstanding.HasValue||Math.Abs(r.NetMinor!.Value)>=filter.MinimumOutstanding.Value)&&
            (!filter.MaximumOutstanding.HasValue||Math.Abs(r.NetMinor!.Value)<=filter.MaximumOutstanding.Value)&&
            (string.IsNullOrEmpty(filter.Search)||r.Tracking.Contains(filter.Search,StringComparison.OrdinalIgnoreCase)||r.Waybill.Contains(filter.Search,StringComparison.OrdinalIgnoreCase)||r.ExternalReference.Contains(filter.Search,StringComparison.OrdinalIgnoreCase))&&
            (!filter.From.HasValue||r.DeliveryDate>=filter.From.Value.Date)&&(!filter.To.HasValue||r.DeliveryDate<=filter.To.Value.Date)).Sum(x=>Math.Abs(x.NetMinor!.Value));
        var totals=new RecoveryTotals(rows.Sum(x=>x.ExpectedMinor),rows.Sum(x=>x.ReportedMinor),rows.Sum(x=>x.ConfirmedMinor),rows.Sum(x=>x.OutstandingMinor),
            rows.Where(x=>x.OverdueDays>0).Sum(x=>x.OutstandingMinor),rows.Where(x=>x.ConfirmedMinor>0&&x.OutstandingMinor>0).Sum(x=>x.OutstandingMinor),
            rows.Sum(x=>x.InvestigationMinor)+unmatched,rows.Where(x=>x.OverdueDays is >=1 and <=7).Sum(x=>x.OutstandingMinor),
            rows.Where(x=>x.OverdueDays is >=8 and <=14).Sum(x=>x.OutstandingMinor),rows.Where(x=>x.OverdueDays is >=15 and <=30).Sum(x=>x.OutstandingMinor),
            rows.Where(x=>x.OverdueDays>30).Sum(x=>x.OutstandingMinor),receiptTotal,receiptTotal-allocated,unmatched);
        return new(rows.OrderByDescending(x=>x.OverdueDays).ThenByDescending(x=>x.OutstandingMinor).ThenBy(x=>x.ShipmentId).ToList(),totals);
    }
    private static long Difference(long a,long b)=>checked((long)Math.Abs((decimal)a-b));
    private static bool Matches(RecoveryRow row,RecoveryFilter filter) =>
        (string.IsNullOrEmpty(filter.Status)||row.SettlementStatus==filter.Status||
            (filter.Status=="Overdue"&&row.OverdueDays>0)||(filter.Status=="Requires investigation"&&row.RequiresInvestigation))&&
        (!filter.From.HasValue||row.DeliveredDate>=filter.From.Value.Date)&&(!filter.To.HasValue||row.DeliveredDate<=filter.To.Value.Date)&&
        (string.IsNullOrEmpty(filter.Search)||row.Tracking.Contains(filter.Search,StringComparison.OrdinalIgnoreCase)||row.OrderNumber.Contains(filter.Search,StringComparison.OrdinalIgnoreCase))&&
        (!filter.MinimumOutstanding.HasValue||row.OutstandingMinor>=filter.MinimumOutstanding.Value)&&
        (!filter.MaximumOutstanding.HasValue||row.OutstandingMinor<=filter.MaximumOutstanding.Value);
}

