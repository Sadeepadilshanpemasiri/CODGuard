using CODGuard.Core;
using CODGuard.Application;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    private static void History(GuardDbContext db, long order, long? shipment, string kind, string previous, string current, string note) =>
        db.StatusHistories.Add(new StatusHistory { OrderId = order, ShipmentId = shipment, Kind = kind, Previous = previous, Current = current, Note = note });

    private static void OrderStatus(GuardDbContext db, Order order, string status, string note)
    {
        if (order.Status == status) return;
        History(db, order.Id, null, "Order", order.Status, status, note);
        order.Status = status; order.UpdatedUtc = DateTime.UtcNow;
    }

    public long Reserve(long orderId, long courierId, decimal delivery, decimal returnFee, decimal codFee, string tracking) => Write(db =>
    {
        var order = db.Orders.Single(x => x.Id == orderId);
        Require(order.Managed && order.Status == "Draft", "Only a draft can be reserved.");
        var courier = db.CourierCompanies.SingleOrDefault(x => x.Id == courierId) ?? throw new ArgumentException("Select a courier.");
        var lines = db.OrderItems.Where(x => x.OrderId == orderId).ToList();
        var totals = Totals(order, lines);
        var shipmentCount = db.Shipments.Count(x => x.OrderId == orderId);
        var trackingNumber = string.IsNullOrWhiteSpace(tracking) ? $"INTERNAL-{order.OrderNumber}-{shipmentCount + 1}" : tracking.Trim();
        Require(!db.Shipments.Any(x => x.CourierCompanyId == courierId && x.TrackingNumber == trackingNumber), "Tracking reference already exists.");
        var shipment = new Shipment { OrderId = orderId, CourierCompanyId = courierId, TrackingNumber = trackingNumber,
            Status = "Pending Dispatch", SettlementStatus = "Not Due", CodAmountMinor = totals.CodMinor,
            DeliveryChargeMinor = BusinessRules.NonnegativeMoney(delivery), ReturnChargeMinor = BusinessRules.NonnegativeMoney(returnFee),
            CodFeeMinor = BusinessRules.NonnegativeMoney(codFee), DeductDeliveryFee=courier.DeductDeliveryFee,
            DeductReturnFee=courier.DeductReturnFee,DeductCodFee=courier.DeductCodFee };
        db.Shipments.Add(shipment); db.SaveChanges();
        foreach (var line in lines)
        {
            db.ShipmentLines.Add(new ShipmentLine { ShipmentId = shipment.Id, OrderItemId = line.Id, Quantity = line.Quantity });
            Move(db, line.ProductId, line.Quantity, 0, line.Quantity, "Reservation", orderId, shipment.Id);
        }
        order.ActualCourierChargeMinor = shipment.DeliveryChargeMinor;
        OrderStatus(db, order, "Reserved", "Stock reserved");
        History(db, orderId, shipment.Id, "Shipment", "", shipment.Status, "Shipment created");
        return shipment.Id;
    });

    public void ReleaseDraft(long orderId) => Write(db =>
    {
        var order = db.Orders.Single(x => x.Id == orderId);
        Require(order.Managed && order.Status == "Reserved", "Only a reserved order can be released.");
        var shipment = db.Shipments.Single(x => x.OrderId == orderId && x.Status == "Pending Dispatch");
        Require(!db.SettlementAllocations.Any(x => x.ShipmentId == shipment.Id), "Shipment has historical settlement records.");
        Require(!db.StatementRecords.Any(x=>x.MatchedShipmentId==shipment.Id&&x.State=="Approved"),"Reverse the approved statement match before releasing this shipment.");
        Transition(db, shipment.Id, "Cancelled", "", "Reservation released", true);
        // Cancelled shipment history remains; remove only its unshipped draft line allocations so the draft can be edited.
        db.ShipmentLines.RemoveRange(db.ShipmentLines.Where(x => x.ShipmentId == shipment.Id));
        return true;
    });

    public void CancelDraft(long orderId) => Write(db =>
    {
        var order = db.Orders.Single(x => x.Id == orderId);
        Require(order.Managed && order.Status == "Draft", "Only a draft may be cancelled here.");
        OrderStatus(db, order, "Cancelled", "Draft cancelled"); return true;
    });

    public void UpdatePendingShipment(long shipmentId, long courierId, decimal delivery, decimal returnFee, decimal codFee, string tracking) => Write(db =>
    {
        var shipment = db.Shipments.Single(x => x.Id == shipmentId);
        var order = db.Orders.Single(x => x.Id == shipment.OrderId);
        Require(order.Managed && shipment.Status == "Pending Dispatch", "Only pending shipments can be edited.");
        Require(!db.SettlementAllocations.Any(x => x.ShipmentId == shipment.Id), "Shipment has historical settlement records.");
        Require(!db.StatementRecords.Any(x=>x.MatchedShipmentId==shipment.Id&&x.State=="Approved"),"Reverse the approved statement match before editing this shipment.");
        var courier=db.CourierCompanies.SingleOrDefault(x=>x.Id==courierId)??throw new ArgumentException("Select a courier.");
        var reference = Required(tracking, "Tracking reference");
        Require(!db.Shipments.Any(x => x.Id != shipmentId && x.CourierCompanyId == courierId && x.TrackingNumber == reference), "Tracking reference already exists.");
        var previous = $"Courier {shipment.CourierCompanyId}, delivery {shipment.DeliveryChargeMinor}, return {shipment.ReturnChargeMinor}, COD fee {shipment.CodFeeMinor}";
        shipment.CourierCompanyId = courierId; shipment.TrackingNumber = reference;
        shipment.DeliveryChargeMinor = BusinessRules.NonnegativeMoney(delivery);
        shipment.ReturnChargeMinor = BusinessRules.NonnegativeMoney(returnFee);
        shipment.CodFeeMinor = BusinessRules.NonnegativeMoney(codFee);
        shipment.DeductDeliveryFee=courier.DeductDeliveryFee;shipment.DeductReturnFee=courier.DeductReturnFee;shipment.DeductCodFee=courier.DeductCodFee;
        shipment.UpdatedUtc = DateTime.UtcNow; order.ActualCourierChargeMinor = shipment.DeliveryChargeMinor; order.UpdatedUtc = DateTime.UtcNow;
        History(db, order.Id, shipmentId, "Shipment details", previous,
            $"Courier {courierId}, delivery {shipment.DeliveryChargeMinor}, return {shipment.ReturnChargeMinor}, COD fee {shipment.CodFeeMinor}", "Pending shipment updated (minor units)");
        return true;
    });

    public void Transition(long shipmentId, string next, string disposition = "", string note = "") =>
        Write(db => { Transition(db, shipmentId, next, disposition, note); return true; });

    public void CompleteReturn(long shipmentId, IReadOnlyList<ReturnQualityLine> quality, string note) =>
        Write(db => { Transition(db, shipmentId, "Returned", "Per product", note, quality: quality); return true; });

    public void BulkDispatch(IReadOnlyList<long> shipmentIds) => Write(db =>
    {
        Require(shipmentIds.Count > 0 && shipmentIds.Distinct().Count() == shipmentIds.Count, "Select distinct pending shipments.");
        foreach (var id in shipmentIds) Transition(db, id, "Dispatched", "", "Bulk dispatch");
        return true;
    });

    private static void Transition(GuardDbContext db, long shipmentId, string next, string disposition, string note,
        bool releaseToDraft = false, IReadOnlyList<ReturnQualityLine>? quality = null, IReadOnlyList<ReturnInspectionInput>? inspection = null)
    {
        var shipment = db.Shipments.Single(x => x.Id == shipmentId);
        var order = db.Orders.Single(x => x.Id == shipment.OrderId);
        Require(order.Managed, "Legacy shipment is read-only. Its stock history was not recorded.");
        Require(BusinessRules.CanTransition(shipment.Status, next), $"Invalid transition from {shipment.Status} to {next}.");
        if(shipment.Status=="Delivered"&&next=="Return In Transit")Required(note,"Reason for return after delivery");
        var lines = (from sl in db.ShipmentLines where sl.ShipmentId == shipmentId
            join item in db.OrderItems on sl.OrderItemId equals item.Id select new { item.ProductId, sl.Quantity }).ToList();
        Require(lines.Count > 0, "Shipment has no inventory allocation.");
        if (next == "Dispatched")
        {
            foreach (var line in lines) Move(db, line.ProductId, -line.Quantity, -line.Quantity, -line.Quantity, "Dispatch", order.Id, shipment.Id);
            shipment.DispatchedUtc = DateTime.UtcNow; OrderStatus(db, order, "Processing", note);
        }
        if (next == "Cancelled")
        {
            Require(!db.SettlementAllocations.Any(x => x.ShipmentId == shipment.Id), "Shipment has historical settlement records.");
            Require(!db.StatementRecords.Any(x=>x.MatchedShipmentId==shipment.Id&&x.State=="Approved"),"Reverse the approved statement match before cancelling this shipment.");
            foreach (var line in lines) Move(db, line.ProductId, -line.Quantity, 0, -line.Quantity, "Reservation Release", order.Id, shipment.Id);
            OrderStatus(db, order, releaseToDraft ? "Draft" : "Cancelled", note);
        }
        if (next == "Delivered")
        {
            shipment.DeliveredUtc = DateTime.UtcNow;
            var courier = db.CourierCompanies.Single(x => x.Id == shipment.CourierCompanyId);
            if (shipment.CodAmountMinor > 0) shipment.SettlementDueUtc = shipment.DeliveredUtc.Value.AddDays(courier.SettlementDays);
            OrderStatus(db, order, "Delivered", note);
        }
        if (next == "Returned")
        {
            Require(disposition is "Restocked" or "Damaged" || quality is not null || inspection is not null, "Confirm the return quality check and disposition.");
            Required(note, "Quality check notes");
            var inspected = quality ?? inspection?.Select(q=>new ReturnQualityLine(q.ProductId,q.Sellable,q.Damaged+q.Lost+q.Pending+q.Unsellable)).ToList() ?? lines.Select(l=>new ReturnQualityLine(l.ProductId,disposition=="Restocked"?l.Quantity:0,
                disposition=="Damaged"?l.Quantity:0)).ToList();
            Require(inspected.Count==lines.Count && inspected.Select(q=>q.ProductId).Distinct().Count()==lines.Count,"Inspect each shipment product exactly once.");
            foreach (var line in lines)
            {
                var check=inspected.SingleOrDefault(x=>x.ProductId==line.ProductId);
                Require(check is not null && check.Restocked>=0 && check.Damaged>=0 &&
                    (long)check.Restocked+check.Damaged==line.Quantity,"Restocked and damaged quantities must equal the shipped quantity.");
                if(check!.Restocked>0)Move(db,line.ProductId,check.Restocked,check.Restocked,0,"Restocked Return",order.Id,shipment.Id);
                if(inspection is null)
                {
                    if(check.Damaged>0)Move(db,line.ProductId,check.Damaged,0,0,"Damaged Return",order.Id,shipment.Id);
                }
                else
                {
                    var q=inspection.Single(x=>x.ProductId==line.ProductId);
                    if(q.Damaged>0)Move(db,line.ProductId,q.Damaged,0,0,"Damaged Return",order.Id,shipment.Id);
                    if(q.Lost>0)Move(db,line.ProductId,q.Lost,0,0,"Lost Return",order.Id,shipment.Id);
                    if(q.Pending>0)Move(db,line.ProductId,q.Pending,0,0,"Pending Return Inspection",order.Id,shipment.Id);
                    if(q.Unsellable>0)Move(db,line.ProductId,q.Unsellable,0,0,"Unsellable Return",order.Id,shipment.Id);
                }
            }
            shipment.ReturnedUtc = DateTime.UtcNow;
            db.Returns.Add(new ParcelReturn { ShipmentId = shipment.Id, Reason = disposition + " · " + note, ReturnFeeMinor = shipment.ReturnChargeMinor });
            OrderStatus(db, order, "Returned", note);
        }
        History(db, order.Id, shipment.Id, "Shipment", shipment.Status, next, note);
        shipment.Status = next; shipment.UpdatedUtc = DateTime.UtcNow;
        var settlement = Settlement(db, shipment);
        if (settlement != shipment.SettlementStatus)
        {
            History(db, order.Id, shipment.Id, "Settlement", shipment.SettlementStatus, settlement, note);
            shipment.SettlementStatus = settlement;
        }
        db.SaveChanges();
    }

    private static string Settlement(GuardDbContext db, Shipment shipment)
    {
        return ReconciliationRules.Status(shipment,ExpectedNet(db,shipment),ConfirmedAmount(db,shipment.Id));
    }
    public void SetDispute(long shipmentId, bool disputed, string note) => Write(db =>
    {
        Required(note, "Dispute reason");
        var shipment = db.Shipments.Single(x => x.Id == shipmentId);
        Require(shipment.Status == "Delivered" && shipment.CodAmountMinor > 0, "Only delivered COD shipments can be disputed.");
        var previous = Settlement(db, shipment);
        shipment.SettlementStatus = disputed ? "Disputed" : "Not Due";
        var next = Settlement(db, shipment);
        shipment.SettlementStatus = next;
        if (previous != next) History(db, shipment.OrderId, shipment.Id, "Settlement", previous, next, note);
        return true;
    });
}

