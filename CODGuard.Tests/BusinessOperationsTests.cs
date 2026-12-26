using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Data.Sqlite;
using ClosedXML.Excel;
using Xunit;

namespace CODGuard.Tests;

public sealed class BusinessOperationsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "CODGuardTests", Guid.NewGuid().ToString("N"));
    private readonly LocalWorkspace workspace;
    private readonly BusinessOperations service;
    private readonly long customer, first, second, courier;

    public BusinessOperationsTests()
    {
        workspace = new LocalWorkspace(root);
        workspace.Setup(new("Shop","Owner","","","en","Light",Path.Combine(root,"backup")),"Courier",false);
        service = new BusinessOperations(workspace);
        customer = service.SaveCustomer(new(0,"Customer","077 123 4567","","Road","Colombo","Colombo",""));
        first = service.SaveProduct(new(0,"SKU-A","Product A","Category","","",80m,150m,2,true,null));
        second = service.SaveProduct(new(0,"SKU-B","Product B","Category","Large","",30m,65m,1,true,null));
        courier = service.Couriers().Single().Id;
        service.AdjustStock(first,"Opening Stock",10,"");
        service.AdjustStock(second,"Opening Stock",10,"");
    }

    private OrderDraft Draft(params DraftLine[] lines) => new(0,new DateTime(2026,12,22),customer,"Customer","0771234567","Road","Colombo","Colombo",
        "Facebook","COD",10m,20m,25m,40m,"",lines);
    private long Create(int quantity=2) => service.SaveDraft(Draft(new DraftLine(first,quantity,150m),new DraftLine(second,1,65m)));
    private long Reserve(long order) => service.Reserve(order,courier,25m,10m,5m,"");
    private StockRow Stock(long id) => service.Stock().Single(x=>x.ProductId==id);

    [Fact]
    public void TotalsValidateDiscountAdvanceAndQuantities()
    {
        var totals=BusinessRules.Calculate([new(2,150m,80m),new(1,65m,30m)],10m,20m,40m,"COD");
        Assert.Equal(36500L,totals.SubtotalMinor);Assert.Equal(19000L,totals.CostMinor);
        Assert.Equal(37500L,totals.TotalMinor);Assert.Equal(33500L,totals.CodMinor);
        Assert.Throws<ArgumentException>(()=>BusinessRules.Calculate([new(1,50,10)],51,0,0,"COD"));
        Assert.Throws<ArgumentException>(()=>BusinessRules.Calculate([new(1,50,10)],0,0,51,"COD"));
        Assert.Throws<ArgumentException>(()=>BusinessRules.Calculate([new(0,50,10)],0,0,0,"COD"));
        Assert.Throws<ArgumentException>(()=>BusinessRules.Calculate([new(1,-5,10)],0,0,0,"COD"));
        Assert.Throws<ArgumentException>(()=>BusinessRules.Calculate([new(1,50,10)],0,0,0,"Prepaid"));
    }

    [Fact]
    public void MultipleProductsAndHistoricalCostStayExact()
    {
        var id=Create();var detail=service.Detail(id);
        Assert.Equal(2,detail.Lines.Count);Assert.StartsWith("CG-",detail.Order.OrderNumber);
        service.SaveProduct(new(first,"SKU-A","Changed name","Category","","",999m,200m,2,true,null));
        var edited=Draft(detail.Lines.Select(x=>new DraftLine(x.ProductId,x.Quantity,Money.FromMinorUnits(x.UnitPriceMinor),x.Id)).ToArray()) with { Id=id };
        service.SaveDraft(edited);
        Assert.Equal(19000L,service.Detail(id).Totals.CostMinor);
        Assert.Equal("Product A",service.Detail(id).Lines.Single(x=>x.ProductId==first).ProductName);
    }

    [Fact]
    public void ReservationReleaseAndRereserve()
    {
        var order=Create();var shipment=Reserve(order);
        Assert.Equal(2,Stock(first).Reserved);Assert.Equal(10,Stock(first).OnHand);
        service.ReleaseDraft(order);
        Assert.Equal(0,Stock(first).Reserved);Assert.Equal("Draft",service.Detail(order).Order.Status);
        var newShipment=Reserve(order);
        Assert.NotEqual(shipment,newShipment);Assert.Equal(2,Stock(first).Reserved);
        Assert.Contains(service.Detail(order).History,x=>x.Current=="Draft"&&x.Previous=="Reserved");
    }

    [Fact]
    public void DispatchAndReturnAreIdempotentAndQualityChecked()
    {
        var order=Create();var shipment=Reserve(order);
        service.Transition(shipment,"Dispatched");
        Assert.Equal(8,Stock(first).OnHand);Assert.Equal(0,Stock(first).Reserved);
        Assert.Throws<ArgumentException>(()=>service.Transition(shipment,"Dispatched"));
        service.Transition(shipment,"In Transit");service.Transition(shipment,"Delivery Failed");service.Transition(shipment,"Return In Transit");
        Assert.Throws<ArgumentException>(()=>service.Transition(shipment,"Returned"));
        service.Transition(shipment,"Returned","Restocked","Seal intact and product inspected");
        Assert.Equal(10,Stock(first).OnHand);Assert.Equal("Returned",service.Detail(order).Order.Status);
        Assert.Equal(1,service.CustomerHistory(customer).Returned);
        Assert.NotEmpty(service.CustomerHistory(customer).Alert);
        Assert.Throws<ArgumentException>(()=>service.Transition(shipment,"Returned","Restocked","Duplicate"));
    }

    [Fact]
    public void DamagedReturnDoesNotRestoreStock()
    {
        var shipment=Reserve(Create());service.Transition(shipment,"Dispatched");service.Transition(shipment,"Return In Transit");
        service.Transition(shipment,"Returned","Damaged","Broken packaging");
        Assert.Equal(8,Stock(first).OnHand);
        Assert.Contains(service.Movements(first),x=>x.Reason=="Damaged Return"&&x.StockDelta==0);
    }
    [Fact]
    public void PerProductReturnQualityIsAtomicAndExact()
    {
        var shipment=Reserve(Create());service.Transition(shipment,"Dispatched");service.Transition(shipment,"Return In Transit");
        Assert.Throws<ArgumentException>(()=>service.CompleteReturn(shipment,[new(first,1,1),new(second,0,0)],"Checked"));
        Assert.Equal(8,Stock(first).OnHand);Assert.Equal(9,Stock(second).OnHand);
        service.CompleteReturn(shipment,[new(first,1,1),new(second,1,0)],"One damaged item; all inspected");
        Assert.Equal(9,Stock(first).OnHand);Assert.Equal(10,Stock(second).OnHand);
    }

    [Fact]
    public void InvalidTransitionsAndSettlementRemainSeparate()
    {
        var order=Create();var shipment=Reserve(order);
        Assert.Throws<ArgumentException>(()=>service.Transition(shipment,"Delivered"));
        Assert.Equal("Not Due",service.Detail(order).Shipments.Single().SettlementStatus);
        service.Transition(shipment,"Dispatched");service.Transition(shipment,"Delivered");
        Assert.Equal("Awaiting Settlement",service.Detail(order).Shipments.Single().SettlementStatus);
        service.SetDispute(shipment,true,"Courier reference query");
        Assert.Equal("Disputed",service.Detail(order).Shipments.Single().SettlementStatus);
        Assert.Equal("Delivered",service.Detail(order).Shipments.Single().Status);
        service.SetDispute(shipment,false,"Resolved");
        Assert.Equal("Awaiting Settlement",service.Detail(order).Shipments.Single().SettlementStatus);
    }

    [Fact]
    public void PendingShipmentOverridesAndSettlementHistoryAreProtected()
    {
        var order=Create();var shipment=Reserve(order);
        service.UpdatePendingShipment(shipment,courier,32.50m,12m,6m,"REAL-REF");
        Assert.Equal(3250L,service.Detail(order).Order.ActualCourierChargeMinor);
        Assert.Equal("REAL-REF",service.Detail(order).Shipments.Single().TrackingNumber);
        service.Transition(shipment,"Dispatched");service.Transition(shipment,"Delivered");
        Assert.Throws<ArgumentException>(()=>service.UpdatePendingShipment(shipment,courier,1,1,1,"Changed"));
        using var db=Database.Open(workspace.DataPath);
        var payment=new SettlementPayment { CourierCompanyId=courier,Reference="TEST-PAYMENT",AmountMinor=1000 };
        db.SettlementPayments.Add(payment);db.SaveChanges();
        db.SettlementAllocations.Add(new SettlementAllocation { SettlementPaymentId=payment.Id,ShipmentId=shipment,AmountMinor=1000 });db.SaveChanges();
        Assert.Equal("Awaiting Settlement",service.Detail(order).Shipments.Single().SettlementStatus);
        payment.AmountMinor=900;
        Assert.Throws<Microsoft.EntityFrameworkCore.DbUpdateException>(()=>db.SaveChanges());
    }

    [Fact]
    public void FailedReservationAndBulkDispatchRollBackCompletely()
    {
        var oversized=service.SaveDraft(Draft(new DraftLine(first,2,150),new DraftLine(second,99,65)));
        Assert.Throws<ArgumentException>(()=>Reserve(oversized));
        Assert.Equal(0,Stock(first).Reserved);Assert.Empty(service.Detail(oversized).Shipments);
        var order=Create();var shipment=Reserve(order);
        Assert.Throws<InvalidOperationException>(()=>service.BulkDispatch([shipment,999999]));
        Assert.Equal(10,Stock(first).OnHand);Assert.Equal(2,Stock(first).Reserved);
        Assert.Equal("Pending Dispatch",service.Detail(order).Shipments.Single().Status);
        Assert.Throws<ArgumentException>(()=>service.AdjustStock(first,"Stock Adjustment",-9,"Count correction"));
    }

    [Fact]
    public async Task ConcurrentReservationsCannotOversell()
    {
        var a=Create(6);var b=Create(6);
        Task<bool> Attempt(long id) => Task.Run(() =>
        {
            try { Reserve(id); return true; }
            catch (ArgumentException) { return false; }
        });
        var attempts=await Task.WhenAll(Attempt(a),Attempt(b));
        Assert.Single(attempts,x=>x);
        Assert.Equal(6,Stock(first).Reserved);
        Assert.Equal(4,Stock(first).Available);
    }

    [Fact]
    public void DuplicateCustomerNumbersNormalize()
    {
        Assert.Equal("+94771234567",BusinessRules.NormalizePhone("0094 77 123 4567"));
        Assert.Throws<ArgumentException>(()=>service.SaveCustomer(new(0,"Duplicate","+94771234567","","","","","")));
        Assert.Throws<ArgumentException>(()=>service.SaveCustomer(new(0,"Duplicate","0761112222","0771234567","","","","")));
    }

    [Fact]
    public void ImportPreviewDuplicatesAndFormulaRejection()
    {
        string[] headers=["Name","Phone"];var mapping=new Dictionary<string,int>{{"Name",0},{"Phone",1}};
        var table=new ImportTable(headers,[new(2,["New Customer","0760000001"]),new(3,["Duplicate","+94760000001"]),new(4,["=HYPERLINK(\"x\")","0760000002"])]);
        var preview=service.Import("Customers",table,mapping,true,TestContext.Current.CancellationToken);
        Assert.Equal(1,preview.Accepted);Assert.Equal(2,preview.Rejected);Assert.Single(service.Customers());
        var result=service.Import("Customers",table,mapping,false,TestContext.Current.CancellationToken);
        Assert.Equal(1,result.Accepted);Assert.Equal(2,service.Customers().Count);
        Assert.Equal(0,service.Import("Customers",table,mapping,false,TestContext.Current.CancellationToken).Accepted);
    }

    [Fact]
    public void ExcelRoundTripAndSafeExport()
    {
        var path=Path.Combine(root,"sample.xlsx");
        using(var workbook=new XLWorkbook())
        {
            var sheet=workbook.AddWorksheet("Data");sheet.Cell("A1").Value="Name";sheet.Cell("B1").Value="Price";
            sheet.Cell("A2").Value="Item";sheet.Cell("B2").Value=19.99;sheet.Cell("A3").FormulaA1="1+1";workbook.SaveAs(path);
        }
        var table=Spreadsheets.Read(path,TestContext.Current.CancellationToken);Assert.Equal("19.99",table.Rows[0].Values[1]);Assert.NotEmpty(table.Rows[1].Error);
        var exported=Path.Combine(root,"export.csv");Spreadsheets.Export(exported,["Name"],[["=2+2"]]);
        Assert.Contains("'=2+2",File.ReadAllText(exported));
        var safeWorkbook=Path.Combine(root,"safe.xlsx");Spreadsheets.Export(safeWorkbook,["Name"],[["=2+2"]]);
        using var checkedWorkbook=new XLWorkbook(safeWorkbook);
        Assert.False(checkedWorkbook.Worksheet(1).Cell("A2").HasFormula);
    }

    [Fact]
    public void OrderImportGroupsAndRollsBackInvalidGroup()
    {
        var fields=Spreadsheets.Fields("Orders");var mapping=fields.Select((f,i)=>(f,i)).ToDictionary(x=>x.f,x=>x.i);
        string[] Row(string reference,string sku,string quantity)=>[reference,"2026-12-22","0771234567","Customer","Road","Colombo","Colombo","Facebook","COD",sku,quantity,"100","10","20","25","40",""];
        var table=new ImportTable(fields,[new(2,Row("R1","SKU-A","2")),new(3,Row("R1","SKU-B","1")),new(4,Row("R2","SKU-A","2")),new(5,Row("R2","BAD","1"))]);
        Assert.Equal(2,service.Import("Orders",table,mapping,true,TestContext.Current.CancellationToken).Accepted);Assert.Empty(service.Orders(new()).Rows);
        var result=service.Import("Orders",table,mapping,false,TestContext.Current.CancellationToken);
        Assert.Equal(2,result.Accepted);Assert.Equal(2,result.Rejected);
        var order=service.Orders(new()).Rows.Single();Assert.Equal(2,service.Detail(order.Id).Lines.Count);
        Assert.Equal(0,service.Import("Orders",table,mapping,false,TestContext.Current.CancellationToken).Accepted);
    }

    [Fact]
    public void UpgradeVersionOnePreservesRows()
    {
        var path=Path.Combine(root,"legacy.sqlite");
        using(var connection=new SqliteConnection($"Data Source={path};Foreign Keys=True"))
        {
            connection.Open();using var command=connection.CreateCommand();
            using var stream=typeof(Database).Assembly.GetManifestResourceStream("CODGuard.Infrastructure.Migrations.001_Initial.sql")!;
            using var reader=new StreamReader(stream);command.CommandText=reader.ReadToEnd();command.ExecuteNonQuery();
            command.CommandText="INSERT INTO SchemaVersions(Version,CreatedUtc,UpdatedUtc) VALUES(1,'2026-01-01','2026-01-01'); INSERT INTO Customers(Name,Phone,Address,CreatedUtc,UpdatedUtc) VALUES('Legacy','0711111111','Address','2026-01-01','2026-01-01');";
            command.ExecuteNonQuery();
        }
        Database.Initialize(path);Database.Initialize(path);
        using var db=Database.Open(path);
        Assert.Equal("Legacy",db.Customers.Single().Name);Assert.Equal(Database.CurrentVersion,db.SchemaVersions.Max(x=>x.Version));
    }

    [Fact]
    public void CustomerAdditionalAddressesAreReusableAndOrderSnapshotIsIndependent()
    {
        var id=service.SaveAddress(new(0,customer,"Office","Office Road","Colombo","Colombo"));
        var order=service.SaveDraft(Draft(new DraftLine(first,1,150)) with { Address="Office Road" });
        service.SaveAddress(new(id,customer,"Office","New address","Gampaha","Negombo"));
        Assert.Equal("Office Road",service.Detail(order).Order.DeliveryAddress);
        Assert.Equal("New address",service.Addresses(customer).Single().Address);
        Assert.Throws<ArgumentException>(()=>service.SaveAddress(new(0,customer,"office","Another","Colombo","Colombo")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if(Directory.Exists(root))Directory.Delete(root,recursive:true);
    }
}
