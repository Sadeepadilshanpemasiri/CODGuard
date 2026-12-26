using System.Text.Json;
using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    private static void Revision(GuardDbContext db,string type,long id,string before,object? after,string reason)
    {
        db.FinanceRevisions.Add(new FinanceRevision{EntityType=type,EntityId=id,BeforeJson=before,
            AfterJson=JsonSerializer.Serialize(after),Reason=Required(reason,"Correction / audit reason")});
        Audit(db,type,id,"FinancialRecordSaved");
    }
    private static object ExpenseSnapshot(Expense e) => new {e.Id,e.ExpenseDate,e.Category,e.Description,e.AmountMinor,e.Reference,e.OrderId,e.ShipmentId,e.Paid,e.PaidDate,e.CoversRecordedCost,e.AttachmentName,e.Voided,
        AttachmentHash=e.Attachment is null?"":Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(e.Attachment))};
    public IReadOnlyList<FinanceRevision> FinanceHistory(string type,long id)
    {
        using var db=Open();
        return db.FinanceRevisions.AsNoTracking().Where(x=>x.EntityType==type&&x.EntityId==id).OrderByDescending(x=>x.Id).ToList();
    }
    public IReadOnlyList<FinanceOrderChoice> FinanceOrders()
    {
        using var db=Open();
        return db.Orders.AsNoTracking().OrderByDescending(x=>x.Id).Select(o=>new FinanceOrderChoice(o.Id,o.OrderNumber,o.Channel,o.Status)).ToList();
    }
    public IReadOnlyList<ExpenseRow> ExpenseRows(FinancePeriod period)
    {
        period.Validate();using var db=Open();
        return db.Expenses.AsNoTracking().Where(x=>x.ExpenseDate>=period.From.Date&&x.ExpenseDate<period.To.Date.AddDays(1))
            .OrderByDescending(x=>x.ExpenseDate).ThenByDescending(x=>x.Id).Select(x=>new ExpenseRow(x.Id,x.ExpenseDate!.Value,x.Category,x.Description,x.AmountMinor,x.Reference,x.OrderId,x.ShipmentId,x.Paid,x.CoversRecordedCost,x.AttachmentName,x.Voided,x.PaidDate)).ToList();
    }
    public (string Name,byte[]? Data) ExpenseAttachment(long id)
    {
        using var db=Open();var e=db.Expenses.AsNoTracking().Single(x=>x.Id==id);
        return (e.AttachmentName,e.Attachment);
    }
    public long SaveExpense(ExpenseInput input)=>Write(db=>
    {
        Require(input.Date!=default&&input.Date.Date<=BusinessRules.BusinessDate,"Enter a valid expense date.");
        var paidDate=input.Paid?(input.PaidDate??input.Date).Date:(DateTime?)null;
        Require(!paidDate.HasValue||paidDate.Value!=default&&paidDate.Value<=BusinessRules.BusinessDate,"Enter a valid date payment was made.");
        Require(FinanceRules.Categories.Contains(input.Category),"Choose an expense category.");
        Require(input.AmountMinor>0,"Expense amount must be positive.");
        var notes=Required(input.Notes,"Expense notes");var reference=input.Reference.Trim();
        var e=input.Id==0?new Expense():db.Expenses.Single(x=>x.Id==input.Id);
        Require(!e.Voided,"A reversed expense cannot be edited.");
        var old=JsonSerializer.Serialize(input.Id==0?null:ExpenseSnapshot(e));
        var shipment=input.ShipmentId is long id?db.Shipments.Single(x=>x.Id==id):null;
        var orderId=shipment?.OrderId??input.OrderId;
        Require(shipment is null||input.OrderId is null||input.OrderId==shipment.OrderId,"Shipment belongs to a different order.");
        var order=orderId is long oid?db.Orders.Single(x=>x.Id==oid):null;
        var other=db.Expenses.Where(x=>!x.Voided&&x.Id!=input.Id);
        Require(reference.Length==0||!other.Any(x=>x.Reference.ToUpper()==reference.ToUpperInvariant()),"Expense reference already exists.");
        Require(!other.Any(x=>x.ExpenseDate==input.Date.Date&&x.Category==input.Category&&x.AmountMinor==input.AmountMinor&&
            x.Description.ToUpper()==notes.ToUpperInvariant()&&x.OrderId==orderId&&x.ShipmentId==input.ShipmentId&&x.Reference==reference),"An identical expense already exists.");
        if(input.Category=="Customer refund")
        {
            Require(order is not null&&order.Status!="Returned"&&input.Paid&&!input.CoversRecordedCost,"Record a paid customer refund against a non-returned order. Returned refunds belong in Returns.");
            var already=other.Where(x=>x.OrderId==orderId&&x.Category=="Customer refund").Sum(x=>x.AmountMinor);
            var maximum=db.OrderItems.Where(x=>x.OrderId==orderId).Sum(x=>x.Quantity*x.UnitPriceMinor)-order!.DiscountMinor+order.DeliveryChargeMinor;
            Require(checked(already+input.AmountMinor)<=maximum,"Refund exceeds the original customer order value.");
        }
        var covers=input.CoversRecordedCost||input.Category=="Courier charges paid separately"&&shipment is not null;
        if(covers)
        {
            Require(shipment is not null&&input.Paid,"Recorded-cost payment requires a shipment and actual payment.");
            var returned=db.Returns.AsNoTracking().FirstOrDefault(x=>x.ShipmentId==shipment!.Id);
            var cap=input.Category switch
            {
                "Courier charges paid separately" => (shipment!.DeductDeliveryFee?0:shipment.DeliveryChargeMinor)
                    +(shipment.Status=="Returned"&& !shipment.DeductReturnFee?shipment.ReturnChargeMinor:0)
                    +((shipment.Status=="Delivered"||shipment.DeliveredUtc.HasValue)&&shipment.CodAmountMinor>0&&!shipment.DeductCodFee?shipment.CodFeeMinor:0),
                "Packaging costs" => returned?.PackagingMinor??0,
                "Repair/reconditioning" => returned?.RepairMinor??0,
                _=>0
            };
            Require(checked(other.Where(x=>x.CoversRecordedCost&&x.ShipmentId==shipment!.Id&&x.Category==input.Category).Sum(x=>x.AmountMinor)+input.AmountMinor)<=cap,
                "Recorded-cost payments exceed the saved separately payable cost.");
        }
        Require(input.Attachment is null||input.Attachment.Length<=10*1024*1024,"Attachment must be at most 10 MB.");
        e.ExpenseDate=input.Date.Date;e.Category=input.Category;e.Description=notes;e.AmountMinor=input.AmountMinor;e.Reference=reference;
        e.OrderId=orderId;e.ShipmentId=input.ShipmentId;e.Paid=input.Paid;e.PaidDate=paidDate;e.CoversRecordedCost=covers;e.UpdatedUtc=DateTime.UtcNow;
        e.AttachmentName=input.Attachment is null?"":Path.GetFileName(input.AttachmentName);e.Attachment=input.Attachment;
        if(input.Id==0)db.Expenses.Add(e);
        db.SaveChanges();Revision(db,"Expense",e.Id,old,ExpenseSnapshot(e),input.Reason);return e.Id;
    });
    public void ReverseExpense(long id,string reason)=>Write(db=>
    {
        var e=db.Expenses.Single(x=>x.Id==id);Require(!e.Voided,"Expense is already reversed.");
        var before=JsonSerializer.Serialize(ExpenseSnapshot(e));e.Voided=true;e.UpdatedUtc=DateTime.UtcNow;
        Revision(db,"Expense",e.Id,before,ExpenseSnapshot(e),reason);return true;
    });

    public IReadOnlyList<ShipmentChoice> ReturnChoices()=>ShipmentChoices().Where(x=>x.Status is "Returned" or "Return In Transit").ToList();
    public ReturnDetail ReturnDetails(long shipmentId)
    {
        using var db=Open();return ReturnDetails(db,db.Shipments.AsNoTracking().Single(x=>x.Id==shipmentId));
    }
    private static ReturnDetail ReturnDetails(GuardDbContext db,Shipment shipment)
    {
        var r=db.Returns.AsNoTracking().Where(x=>x.ShipmentId==shipment.Id).OrderByDescending(x=>x.Id).FirstOrDefault();
        var order=db.Orders.AsNoTracking().Single(x=>x.Id==shipment.OrderId);
        var items=db.OrderItems.AsNoTracking().Where(x=>x.OrderId==order.Id).ToList();
        var allocations=db.ShipmentLines.AsNoTracking().Where(x=>x.ShipmentId==shipment.Id).ToList();
        var saved=db.ReturnLineInspections.AsNoTracking().Where(x=>x.ShipmentId==shipment.Id).ToDictionary(x=>x.ProductId);
        var moves=db.InventoryTransactions.AsNoTracking().Where(x=>x.ShipmentId==shipment.Id&&(x.Reason=="Restocked Return"||x.Reason=="Damaged Return")).ToList();
        return BuildReturnDetail(shipment,r,order,items,allocations,saved,moves);
    }
    private static ReturnDetail BuildReturnDetail(Shipment shipment,ParcelReturn? r,Order order,IReadOnlyList<OrderItem> items,
        IReadOnlyList<ShipmentLine> allocations,IReadOnlyDictionary<long,ReturnLineInspection> saved,IReadOnlyList<InventoryTransaction> moves)
    {
        var lines=new List<ReturnInspectionRow>();
        foreach(var item in items)
        {
            var quantity=allocations.Count==0?item.Quantity:allocations.Where(a=>a.OrderItemId==item.Id).Sum(a=>a.Quantity);
            if(quantity==0)continue;
            var prior=saved.GetValueOrDefault(item.ProductId);
            var sellable=moves.Where(m=>m.ProductId==item.ProductId&&m.Reason=="Restocked Return").Sum(m=>m.Quantity);
            var damaged=moves.Where(m=>m.ProductId==item.ProductId&&m.Reason=="Damaged Return").Sum(m=>m.Quantity);
            var known=prior is not null||shipment.Status=="Returned"&&sellable+damaged==quantity;
            lines.Add(new(item.ProductId,item.ProductName,quantity,item.UnitCostMinor,prior?.Sellable??sellable,prior?.Damaged??damaged,
                prior?.Lost??0,prior?.Pending??(known?0:quantity),prior?.Unsellable??0,known));
        }
        return new(shipment.Id,shipment.TrackingNumber,shipment.Status,r?.ReturnDate??(shipment.ReturnedUtc is DateTime date?ReconciliationRules.LocalDate(date):null),
            r?.Reason??"",r?.ReturnTracking??"",r?.ForwardFeeMinor??shipment.DeliveryChargeMinor,r?.ReturnFeeMinor??shipment.ReturnChargeMinor,
            shipment.DeliveredUtc.HasValue&&shipment.CodAmountMinor>0?shipment.CodFeeMinor:0,
            r?.PackagingMinor??0,r?.RefundMinor??0,r?.RepairMinor??0,r?.DamageAssessment??"",r?.DisputeNotes??"",lines,
            items.Count>0?items.Sum(i=>i.UnitPriceMinor*i.Quantity)-order.DiscountMinor+order.DeliveryChargeMinor:null,r?.RefundDate);
    }
    public void SaveReturn(ReturnInput input)=>Write(db=>
    {
        var s=db.Shipments.Single(x=>x.Id==input.ShipmentId);
        Require(s.Status is "Return In Transit" or "Returned","Shipment must be returning or returned.");
        var old=ReturnDetails(db,s);var prior=JsonSerializer.Serialize(old);
        Require(input.Date!=default&&input.Date.Date<=BusinessRules.BusinessDate,"Enter the actual return date.");
        Require(s.DispatchedUtc is null||input.Date.Date>=ReconciliationRules.LocalDate(s.DispatchedUtc.Value),"Return date precedes dispatch.");
        Require(new[]{input.ForwardMinor,input.ReturnMinor,input.PackagingMinor,input.RefundMinor,input.RepairMinor}.All(x=>x>=0),"Return amounts must be nonnegative.");
        var refundDate=input.RefundMinor>0?(input.RefundDate??input.Date).Date:(DateTime?)null;
        Require(!refundDate.HasValue||refundDate.Value!=default&&refundDate.Value<=BusinessRules.BusinessDate,"Enter an actual refund payment date.");
        var reason=Required(input.Reason,"Return reason");var assessment=Required(input.Assessment,"Damage / inspection assessment");
        var order=db.Orders.Single(x=>x.Id==s.OrderId);
        Require(input.RefundMinor==0||old.PotentialSaleMinor.HasValue&&input.RefundMinor<=old.PotentialSaleMinor.Value-db.Expenses.Where(x=>!x.Voided&&x.OrderId==order.Id&&x.Category=="Customer refund").Sum(x=>x.AmountMinor),"Refund exceeds the original customer order value after recorded refunds.");
        Require(input.Inspections.Count==old.Inspections.Count&&input.Inspections.Select(x=>x.ProductId).Distinct().Count()==old.Inspections.Count,"Inspect each shipment line once.");
        foreach(var line in old.Inspections)
        {
            var q=input.Inspections.Single(x=>x.ProductId==line.ProductId);
            Require(new[]{q.Sellable,q.Damaged,q.Lost,q.Pending,q.Unsellable}.All(x=>x>=0)&&
                (long)q.Sellable+q.Damaged+q.Lost+q.Pending+q.Unsellable==line.Quantity,"Disposition quantities must equal shipped quantity.");
            if(s.Status=="Returned")
            {
                Require(line.Known||!order.Managed,"Managed historical inventory without reliable movement evidence requires review.");
            }
        }
        if(s.Status=="Return In Transit")
        {
            Require(old.Inspections.Count>0,"No shipment inventory allocation.");
            Transition(db,s.Id,"Returned","Per product",assessment,inspection:input.Inspections);
        }
        else if(order.Managed)
            foreach(var line in old.Inspections)
            {
                var q=input.Inspections.Single(x=>x.ProductId==line.ProductId);
                var delta=q.Sellable-line.Sellable;
                if(delta!=0)Move(db,line.ProductId,delta,delta,0,delta>0?"Inspected Return Restock":"Return Inspection Correction",order.Id,s.Id);
            }
        foreach(var q in input.Inspections)
        {
            var saved=db.ReturnLineInspections.SingleOrDefault(x=>x.ShipmentId==s.Id&&x.ProductId==q.ProductId);
            if(saved is null){saved=new ReturnLineInspection{ShipmentId=s.Id,ProductId=q.ProductId};db.ReturnLineInspections.Add(saved);}
            saved.Sellable=q.Sellable;saved.Damaged=q.Damaged;saved.Lost=q.Lost;saved.Pending=q.Pending;saved.Unsellable=q.Unsellable;
        }
        var r=db.Returns.Where(x=>x.ShipmentId==s.Id).OrderByDescending(x=>x.Id).FirstOrDefault();
        if(r is null){r=new ParcelReturn{ShipmentId=s.Id};db.Returns.Add(r);}
        r.ReturnDate=input.Date.Date;r.Reason=reason;r.ReturnTracking=input.Tracking.Trim();r.ForwardFeeMinor=input.ForwardMinor;r.ReturnFeeMinor=input.ReturnMinor;
        r.PackagingMinor=input.PackagingMinor;r.RefundMinor=input.RefundMinor;r.RefundDate=refundDate;r.RepairMinor=input.RepairMinor;r.DamageAssessment=assessment;r.DisputeNotes=input.DisputeNotes.Trim();r.UpdatedUtc=DateTime.UtcNow;
        var covered=db.Expenses.Where(x=>x.ShipmentId==s.Id&&x.CoversRecordedCost&&!x.Voided);
        Require(covered.Where(x=>x.Category=="Courier charges paid separately").Sum(x=>x.AmountMinor)<=
            (s.DeductDeliveryFee?0:input.ForwardMinor)+(s.DeductReturnFee?0:input.ReturnMinor)+(!s.DeductCodFee&&s.DeliveredUtc.HasValue&&s.CodAmountMinor>0?s.CodFeeMinor:0)&&
            covered.Where(x=>x.Category=="Packaging costs").Sum(x=>x.AmountMinor)<=input.PackagingMinor&&
            covered.Where(x=>x.Category=="Repair/reconditioning").Sum(x=>x.AmountMinor)<=input.RepairMinor,"Reverse or correct recorded-cost payments before reducing the cost.");
        s.DeliveryChargeMinor=input.ForwardMinor;s.ReturnChargeMinor=input.ReturnMinor;s.UpdatedUtc=DateTime.UtcNow;
        db.SaveChanges();UpdateSettlement(db,s,"Return costs reviewed");Revision(db,"Return",s.Id,prior,ReturnDetails(db,s),input.AuditReason);return true;
    });
}
