using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public bool CanCreateSyntheticExample => workspace.IsDemo;

    public long CreateSyntheticReconciliationExample() => Write(db=>
    {
        Require(workspace.IsDemo,"Synthetic financial examples may only be created in the isolated demo workspace.");
        const string name="SYNTHETIC COD recovery example";
        var existing=db.CourierCompanies.SingleOrDefault(x=>x.Name==name);
        if(existing is not null)return existing.Id;
        var courier=new CourierCompany{Name=name,SettlementDays=3,Notes="SYNTHETIC TEST DATA — no real courier or bank transaction."};
        var customer=new Customer{Name="SYNTHETIC example customer",Address="Synthetic address",District="Colombo",City="Colombo"};
        var product=new Product{Sku="SYNTH-COD-ONLY",Name="Synthetic example item",Active=false};
        db.CourierCompanies.Add(courier);db.Customers.Add(customer);db.Products.Add(product);db.SaveChanges();
        var samples=new[]{(Suffix:"A",Cod:500000L,Fee:30000L,Paid:470000L),(Suffix:"B",Cod:300000L,Fee:15000L,Paid:250000L),(Suffix:"C",Cod:600000L,Fee:40000L,Paid:0L)};
        var now=DateTime.UtcNow;var delivered=now.AddDays(-10);
        var shipments=new List<Shipment>();
        foreach(var sample in samples)
        {
            var order=new Order{OrderNumber="SYNTH-ORDER-"+sample.Suffix,CustomerId=customer.Id,CustomerName=customer.Name,DeliveryAddress=customer.Address,
                District=customer.District,City=customer.City,OrderDate=ReconciliationRules.LocalDate(delivered),Status="Delivered",Managed=false,Notes="Synthetic historical example"};
            db.Orders.Add(order);db.SaveChanges();
            db.OrderItems.Add(new OrderItem{OrderId=order.Id,ProductId=product.Id,Sku=product.Sku,ProductName=product.Name,Quantity=1,UnitPriceMinor=sample.Cod});
            var s=new Shipment{OrderId=order.Id,CourierCompanyId=courier.Id,TrackingNumber="SYNTH-"+sample.Suffix,Status="Delivered",
                CodAmountMinor=sample.Cod,DeliveryChargeMinor=sample.Fee,DeliveredUtc=delivered,SettlementDueUtc=delivered.AddDays(courier.SettlementDays),
                SettlementStatus="Awaiting Settlement"};
            db.Shipments.Add(s);shipments.Add(s);
        }
        db.SaveChanges();
        var receipt=new BankReceipt{CourierCompanyId=courier.Id,Reference="SYNTH-BANK-7200",NormalizedReference="SYNTH-BANK-7200",
            ReceiptDate=BusinessRules.BusinessDate,AmountMinor=720000,EvidenceNote="SYNTHETIC TEST ONLY: fictitious bank receipt for acceptance example."};
        db.BankReceipts.Add(receipt);db.SaveChanges();
        for(var i=0;i<samples.Length;i++)
            if(samples[i].Paid>0)db.BankAllocations.Add(new BankAllocation{BankReceiptId=receipt.Id,ShipmentId=shipments[i].Id,AmountMinor=samples[i].Paid,Reason="SYNTHETIC allocation"});
        db.SaveChanges();foreach(var s in shipments)UpdateSettlement(db,s,"SYNTHETIC bank confirmation fixture");
        Audit(db,"CourierCompany",courier.Id,"SyntheticRecoveryExampleCreated");return courier.Id;
    });
}

