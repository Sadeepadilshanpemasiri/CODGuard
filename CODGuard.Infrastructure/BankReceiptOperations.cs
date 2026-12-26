using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public CourierTerms Terms(long courierId)
    {
        using var db=Open();var c=db.CourierCompanies.AsNoTracking().Single(x=>x.Id==courierId);
        return new(c.Id,c.DeductDeliveryFee,c.DeductReturnFee,c.DeductCodFee,c.SettlementToleranceMinor);
    }
    public void SaveTerms(CourierTerms terms) => Write(db=>
    {
        Require(terms.ToleranceMinor>=0,"Comparison tolerance must be nonnegative.");
        var c=db.CourierCompanies.Single(x=>x.Id==terms.CourierId);
        c.DeductDeliveryFee=terms.DeductDelivery;c.DeductReturnFee=terms.DeductReturn;c.DeductCodFee=terms.DeductCod;
        c.SettlementToleranceMinor=terms.ToleranceMinor;c.UpdatedUtc=DateTime.UtcNow;
        Audit(db,"CourierCompany",c.Id,"SettlementTermsSaved");return true;
    });
    public void CorrectShipmentTerms(long shipmentId,bool delivery,bool returned,bool cod,string reason) => Write(db=>
    {
        var clean=Required(reason,"Terms correction reason");var s=db.Shipments.Single(x=>x.Id==shipmentId);
        Require(s.Status is "Delivered" or "Returned","Use settlement corrections for delivered or returned shipments.");
        var prior=$"Delivery deducted={s.DeductDeliveryFee}; return deducted={s.DeductReturnFee}; COD fee deducted={s.DeductCodFee}";
        s.DeductDeliveryFee=delivery;s.DeductReturnFee=returned;s.DeductCodFee=cod;s.UpdatedUtc=DateTime.UtcNow;
        Require(checked(ReconciliationRules.Expected(s,0).NetMinor+ExpectedCorrection(db,s.Id))>=0,"Terms correction would make the expected balance negative.");
        History(db,s.OrderId,s.Id,"Settlement terms",prior,$"Delivery deducted={delivery}; return deducted={returned}; COD fee deducted={cod}",clean);
        UpdateSettlement(db,s,"Shipment fee treatment corrected");return true;
    });
    public Shipment Shipment(long id)
    {
        using var db=Open();return db.Shipments.AsNoTracking().Single(x=>x.Id==id);
    }

    private static IQueryable<BankReceipt> ActiveReceipts(GuardDbContext db) => db.BankReceipts.Where(r=>!db.BankReceiptReversals.Any(v=>v.BankReceiptId==r.Id));
    private static IQueryable<BankAllocation> ActiveAllocations(GuardDbContext db) => db.BankAllocations.Where(a=>
        !db.BankAllocationReversals.Any(v=>v.BankAllocationId==a.Id)&&!db.BankReceiptReversals.Any(v=>v.BankReceiptId==a.BankReceiptId));
    private static long ConfirmedAmount(GuardDbContext db,long shipmentId) => ActiveAllocations(db).Where(x=>x.ShipmentId==shipmentId).Sum(x=>x.AmountMinor);
    private static long ExpectedCorrection(GuardDbContext db,long shipmentId) => db.ExpectedAdjustments.Where(x=>x.ShipmentId==shipmentId).Sum(x=>x.AmountMinor);
    private static long ExpectedNet(GuardDbContext db,Shipment s) => ReconciliationRules.Expected(s,ExpectedCorrection(db,s.Id)).NetMinor;

    public long ConfirmBankReceipt(long courierId,string bankReference,DateTime date,long amountMinor,string evidenceNote) => Write(db=>
    {
        Require(db.CourierCompanies.Any(x=>x.Id==courierId),"Select a courier.");
        var reference=Required(bankReference,"Bank transaction reference");var normalized=ReconciliationRules.Reference(reference);
        Require(amountMinor>0,"Confirmed bank receipt must be positive.");
        Require(date!=default&&date.Date<=BusinessRules.BusinessDate,"Enter the date money reached the bank (not a future date).");
        Require(!ActiveReceipts(db).Any(x=>x.NormalizedReference==normalized),"Active bank transaction reference already exists. Include the account identifier if bank references repeat between accounts.");
        var row=new BankReceipt{CourierCompanyId=courierId,Reference=reference,NormalizedReference=normalized,ReceiptDate=date.Date,
            AmountMinor=amountMinor,EvidenceNote=Required(evidenceNote,"Bank confirmation evidence")};
        db.BankReceipts.Add(row);db.SaveChanges();Audit(db,"BankReceipt",row.Id,"BankReceiptConfirmed");return row.Id;
    });
    public IReadOnlyList<ReceiptRow> Receipts(long? courierId=null)
    {
        using var db=Open();
        var query=db.BankReceipts.AsNoTracking().AsQueryable();
        if(courierId is long courier)query=query.Where(x=>x.CourierCompanyId==courier);
        var receipts=query.OrderByDescending(x=>x.ReceiptDate).ThenByDescending(x=>x.Id).ToList();
        var ids=receipts.Select(x=>x.Id).ToArray();
        var amounts=ActiveAllocations(db).AsNoTracking().Where(x=>ids.Contains(x.BankReceiptId)).GroupBy(x=>x.BankReceiptId)
            .Select(g=>new{Id=g.Key,Amount=g.Sum(x=>x.AmountMinor)}).ToDictionary(x=>x.Id,x=>x.Amount);
        var reversed=db.BankReceiptReversals.AsNoTracking().Where(x=>ids.Contains(x.BankReceiptId)).ToDictionary(x=>x.BankReceiptId);
        var couriers=db.CourierCompanies.AsNoTracking().ToDictionary(x=>x.Id,x=>x.Name);
        return receipts.Select(r=>new ReceiptRow(r.Id,r.Reference,couriers[r.CourierCompanyId],r.ReceiptDate,r.AmountMinor,
            amounts.GetValueOrDefault(r.Id),reversed.ContainsKey(r.Id),r.EvidenceNote,r.ConfirmedUtc,
            reversed.GetValueOrDefault(r.Id)?.Reason??"",reversed.GetValueOrDefault(r.Id)?.CreatedUtc)).ToList();
    }
    public IReadOnlyList<AllocationRow> Allocations(long receiptId)
    {
        using var db=Open();
        var data=(from a in db.BankAllocations.AsNoTracking().Where(x=>x.BankReceiptId==receiptId)
            join s in db.Shipments.AsNoTracking() on a.ShipmentId equals s.Id
            join v in db.BankAllocationReversals.AsNoTracking() on a.Id equals v.BankAllocationId into reversals
            from reversal in reversals.DefaultIfEmpty()
            orderby a.Id descending
            select new {a.Id,a.ShipmentId,s.TrackingNumber,a.AmountMinor,a.Reason,a.CreatedUtc,Reversal=reversal}).ToList();
        return data.Select(x=>new AllocationRow(x.Id,x.ShipmentId,x.TrackingNumber,x.AmountMinor,x.Reason,x.Reversal!=null,
            x.CreatedUtc,x.Reversal?.Reason??"",x.Reversal?.CreatedUtc)).ToList();
    }
    public void AllocateReceipt(long receiptId,IReadOnlyList<AllocationInput> allocations) => Write(db=>
    {
        var receipt=ActiveReceipts(db).SingleOrDefault(x=>x.Id==receiptId)??throw new ArgumentException("Select an active confirmed bank receipt.");
        Require(allocations.Count>0&&allocations.All(x=>x.AmountMinor>0),"Allocate positive amounts.");
        Require(allocations.Select(x=>x.ShipmentId).Distinct().Count()==allocations.Count,"Allocate each shipment once per operation.");
        var available=receipt.AmountMinor-ActiveAllocations(db).Where(x=>x.BankReceiptId==receiptId).Sum(x=>x.AmountMinor);
        Require(allocations.Sum(x=>x.AmountMinor)<=available,"Allocation exceeds the unallocated confirmed receipt amount.");
        var shipments=new List<Shipment>();
        foreach(var allocation in allocations)
        {
            var s=db.Shipments.SingleOrDefault(x=>x.Id==allocation.ShipmentId)??throw new ArgumentException("Shipment does not exist.");
            Require(s.CourierCompanyId==receipt.CourierCompanyId,"Shipment and bank receipt must belong to the same courier.");
            Require(s.Status is "Delivered" or "Returned" || s.Status=="Return In Transit"&&s.DeliveredUtc.HasValue,"Allocate confirmed receipts to delivered or returned shipments.");
            db.BankAllocations.Add(new BankAllocation{BankReceiptId=receiptId,ShipmentId=s.Id,AmountMinor=allocation.AmountMinor,
                Reason=Required(allocation.Reason,"Allocation reason (explain any overpayment)")});
            shipments.Add(s);
        }
        db.SaveChanges();
        foreach(var s in shipments)UpdateSettlement(db,s,"Confirmed bank receipt allocated");
        Audit(db,"BankReceipt",receiptId,"BankReceiptAllocated");return true;
    });
    public void ReverseAllocation(long allocationId,string reason) => Write(db=>
    {
        var clean=Required(reason,"Allocation reversal reason");
        var row=ActiveAllocations(db).SingleOrDefault(x=>x.Id==allocationId)??throw new ArgumentException("Allocation is already reversed or unavailable.");
        db.BankAllocationReversals.Add(new BankAllocationReversal{BankAllocationId=row.Id,Reason=clean});db.SaveChanges();
        UpdateSettlement(db,db.Shipments.Single(x=>x.Id==row.ShipmentId),"Bank allocation reversed: "+clean);
        Audit(db,"BankAllocation",row.Id,"BankAllocationReversed");return true;
    });
    public void ReverseReceipt(long receiptId,string reason) => Write(db=>
    {
        var clean=Required(reason,"Receipt reversal reason");
        Require(ActiveReceipts(db).Any(x=>x.Id==receiptId),"Receipt is already reversed or unavailable.");
        var allocations=ActiveAllocations(db).Where(x=>x.BankReceiptId==receiptId).ToList();
        foreach(var a in allocations)db.BankAllocationReversals.Add(new BankAllocationReversal{BankAllocationId=a.Id,Reason=clean});
        db.SaveChanges();
        db.BankReceiptReversals.Add(new BankReceiptReversal{BankReceiptId=receiptId,Reason=clean});db.SaveChanges();
        foreach(var id in allocations.Select(x=>x.ShipmentId).Distinct())UpdateSettlement(db,db.Shipments.Single(x=>x.Id==id),"Bank receipt reversed: "+clean);
        Audit(db,"BankReceipt",receiptId,"BankReceiptReversed");return true;
    });
    public IReadOnlyList<ExpectedAdjustment> ExpectedAdjustments(long shipmentId)
    {
        using var db=Open();return db.ExpectedAdjustments.AsNoTracking().Where(x=>x.ShipmentId==shipmentId).OrderByDescending(x=>x.Id).ToList();
    }
    public long AdjustExpected(long shipmentId,long amountMinor,string reason) => Write(db=>
    {
        Require(amountMinor!=0,"Expected adjustment must be nonzero.");
        var s=db.Shipments.Single(x=>x.Id==shipmentId);
        Require(s.Status is "Delivered" or "Returned","Select a delivered or returned shipment.");
        Require(checked(ReconciliationRules.Expected(s,0).NetMinor+ExpectedCorrection(db,s.Id)+amountMinor)>=0,"Adjustment would make the expected balance negative.");
        var row=new ExpectedAdjustment{ShipmentId=shipmentId,AmountMinor=amountMinor,Reason=Required(reason,"Expected adjustment reason")};
        db.ExpectedAdjustments.Add(row);db.SaveChanges();UpdateSettlement(db,s,"Expected amount adjusted");
        Audit(db,"ExpectedAdjustment",row.Id,"ExpectedAdjusted");return row.Id;
    });
    public void ReverseExpectedAdjustment(long adjustmentId,string reason) => Write(db=>
    {
        var row=db.ExpectedAdjustments.Single(x=>x.Id==adjustmentId);
        Require(row.ReversesId is null&&!db.ExpectedAdjustments.Any(x=>x.ReversesId==row.Id),"Adjustment is already a reversal or has been reversed.");
        var s=db.Shipments.Single(x=>x.Id==row.ShipmentId);var amount=checked(-row.AmountMinor);
        Require(checked(ReconciliationRules.Expected(s,0).NetMinor+ExpectedCorrection(db,s.Id)+amount)>=0,"Reversal would make the expected balance negative.");
        db.ExpectedAdjustments.Add(new ExpectedAdjustment{ShipmentId=s.Id,ReversesId=row.Id,AmountMinor=amount,Reason=Required(reason,"Reversal reason")});
        db.SaveChanges();UpdateSettlement(db,s,"Expected adjustment reversed");Audit(db,"ExpectedAdjustment",row.Id,"ExpectedAdjustmentReversed");return true;
    });
    private static void UpdateSettlement(GuardDbContext db,Shipment shipment,string reason)
    {
        var status=ReconciliationRules.Status(shipment,ExpectedNet(db,shipment),ConfirmedAmount(db,shipment.Id));
        if(status==shipment.SettlementStatus)return;
        History(db,shipment.OrderId,shipment.Id,"Settlement",shipment.SettlementStatus,status,reason);
        shipment.SettlementStatus=status;shipment.UpdatedUtc=DateTime.UtcNow;
    }
}

