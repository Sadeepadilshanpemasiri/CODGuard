using System.Diagnostics;
using ClosedXML.Excel;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CODGuard.Tests;

public sealed class ReconciliationTests : IDisposable
{
    private readonly string root=Path.Combine(Path.GetTempPath(),"CODGuardTests",Guid.NewGuid().ToString("N"));
    private readonly LocalWorkspace workspace;
    private readonly BusinessOperations service;
    private readonly long courier,customer,product;
    private readonly ITestOutputHelper output;
    private int serial;
    private static readonly string[] Fields=StatementFiles.Fields;
    private static readonly Dictionary<string,int> Mapping=Fields.Select((f,i)=>(f,i)).ToDictionary(x=>x.f,x=>x.i);
    private static readonly DateTime AsOf=new(2026,12,22);
    public ReconciliationTests(ITestOutputHelper output)
    {
        this.output=output;
        workspace=new LocalWorkspace(root);
        workspace.Setup(new("Test","Owner","","","en","Light",Path.Combine(root,"backup")),"Main Courier",false);
        service=new BusinessOperations(workspace);courier=service.Couriers().Single().Id;
        customer=service.SaveCustomer(new(0,"Buyer","0711234567","","Address","Colombo","Colombo",""));
        product=service.SaveProduct(new(0,"TEST-COD-SKU","Test item","","","",0,1,0,true,null));
    }

    private long Shipment(string tracking,long cod=500000,long fee=30000,int overdue=5,long? company=null,string? orderRef=null,
        bool deducted=true,string status="Delivered")
    {
        using var db=Database.Open(workspace.DataPath);
        var order=new Order{CustomerId=customer,OrderNumber=orderRef??$"ORDER-{++serial}",Status=status,OrderDate=AsOf.AddDays(-20),
            CustomerName="Buyer",CustomerPhone="0711234567",DeliveryAddress="Address",Managed=true};
        db.Orders.Add(order);db.SaveChanges();
        db.OrderItems.Add(new OrderItem{OrderId=order.Id,ProductId=product,Sku="TEST-COD-SKU",ProductName="Test item",Quantity=1,UnitPriceMinor=cod});
        var s=new Shipment{OrderId=order.Id,CourierCompanyId=company??courier,TrackingNumber=tracking,CodAmountMinor=cod,
            DeliveryChargeMinor=fee,DeductDeliveryFee=deducted,Status=status,DeliveredUtc=AsOf.AddDays(-15),SettlementDueUtc=AsOf.AddDays(-overdue),SettlementStatus="Awaiting Settlement"};
        db.Shipments.Add(s);db.SaveChanges();return s.Id;
    }
    private static string[] Row(string tracking,string reference,string net,string cod="5000",string delivery="300",string waybill="",string order="",string other="",string status="Delivered")=>
        [tracking,waybill,order,"2026-12-01",status,cod,delivery,"0","0",other,net,"2026-12-10",reference];
    private StatementSource Source(params string[][] rows)
    {
        var path=Path.Combine(root,$"statement-{++serial}.csv");
        File.WriteAllLines(path,new[]{string.Join(",",Fields)}.Concat(rows.Select(x=>string.Join(",",x.Select(v=>"\""+v.Replace("\"","\"\"")+"\"")))));
        return StatementFiles.Read(path,TestContext.Current.CancellationToken);
    }
    private StatementPreview Preview(StatementSource source,string type=ReconciliationRules.Remittance)=>
        service.Preview(source,courier,type,Mapping,"yyyy-MM-dd",TestContext.Current.CancellationToken);
    private long Import(StatementSource source,string type=ReconciliationRules.Remittance)=>service.ImportStatement(Preview(source,type),TestContext.Current.CancellationToken);
    private long Receipt(long amount,string reference="BANK-1",long? company=null)=>service.ConfirmBankReceipt(company??courier,reference,BusinessRules.BusinessDate,amount,"Bank statement checked");
    private RecoveryRow Balance(long id)=>service.Recovery(new(CourierId:courier,AsOf:AsOf)).Rows.Single(r=>r.ShipmentId==id);

    [Fact]
    public void ExactMatchAndVerifiedReferenceAreDeterministic()
    {
        var id=Shipment("000-ABC 123",orderRef:"VERIFIED-ORDER");
        var other=service.SaveCourier(new(0,"Other Courier","",0,0,0,7,""));
        Shipment("000ABC123",company:other);
        var preview=Preview(Source(Row(" 000abc123 ","TX-1","4700"),Row("","TX-2","4700",order:"VERIFIED-ORDER")));
        Assert.Equal(2,preview.AutoMatched);
        Assert.Equal("Exact tracking",preview.Records[0].MatchKind);
        Assert.Equal("Verified order reference",preview.Records[1].MatchKind);
        Assert.All(preview.Records,r=>Assert.Equal(id,r.ProposedShipmentId));
    }

    [Fact]
    public void AmbiguousTrackingAndUnmatchedSuggestionsNeverAutoApprove()
    {
        var first=Shipment("A-123456");Shipment("A123456");
        var batch=Import(Source(Row("a123456","TX-A","4700"),Row("different123456","TX-B","4700"),Row("unknown","TX-C","4700")));
        var rows=service.StatementRows(batch);
        Assert.Equal("Ambiguous",rows[0].MatchKind);Assert.Null(rows[0].ProposedShipmentId);
        Assert.Equal("Suggested",rows[1].MatchKind);Assert.Equal("Unmatched",rows[2].MatchKind);
        Assert.Throws<ArgumentException>(()=>service.ApproveBatch(batch,"Automatic review"));
        service.ApproveStatement(rows[0].Id,first,"Verified courier tracking agreement");
        Assert.Equal("Approved",service.StatementRows(batch)[0].State);
        Assert.Single(service.Decisions(rows[0].Id));
    }

    [Fact]
    public void DuplicateFilesAndRowsNeverRepeatReportedRemittance()
    {
        var id=Shipment("TRACK-1");
        var source=Source(Row("TRACK-1","TX-1","4700"),Row(" track1 ","TX-1","4700.00"));
        var batch=Import(source);
        Assert.True(Preview(source).DuplicateFile);
        Assert.Throws<ArgumentException>(()=>Import(source));
        var rows=service.StatementRows(batch);
        Assert.Equal("Duplicate",rows[1].State);
        Assert.Equal(1,service.ApproveBatch(batch,"Reviewed file"));
        var later=Import(Source(Row("TRACK-1","TX-1","4600")));
        Assert.Equal("Duplicate",service.StatementRows(later).Single().State);
        Assert.Equal(470000L,Balance(id).ReportedMinor);
        Assert.Equal(0L,Balance(id).ConfirmedMinor);
    }

    [Fact]
    public void ReportedAndConfirmedAmountsRemainSeparateWithMultipleAllocations()
    {
        var id=Shipment("SHIP-1");
        var batch=Import(Source(Row("SHIP-1","TX-1","2500"),Row("SHIP-1","TX-2","2200")));
        foreach(var row in service.StatementRows(batch))
        {
            Assert.True(row.RequiresReview);
            service.ApproveStatement(row.Id,id,"Reviewed separate installment");
        }
        var reported=Balance(id);
        Assert.Equal(470000,reported.ExpectedMinor);Assert.Equal(470000,reported.ReportedMinor);Assert.Equal(0,reported.ConfirmedMinor);
        var receipt=Receipt(250000);service.AllocateReceipt(receipt,[new(id,200000,"Bank portion")]);
        service.AllocateReceipt(receipt,[new(id,50000,"Bank remainder")]);
        var partial=Balance(id);Assert.Equal(250000,partial.ConfirmedMinor);Assert.Equal(220000,partial.OutstandingMinor);Assert.Equal("Partially Settled",partial.SettlementStatus);
        var later=Receipt(220000,"BANK-2");service.AllocateReceipt(later,[new(id,220000,"Remaining receipt")]);
        Assert.Equal("Settled",Balance(id).SettlementStatus);Assert.Equal(0,Balance(id).OutstandingMinor);
        using var db=Database.Open(workspace.DataPath);var orderId=db.Shipments.Single(s=>s.Id==id).OrderId;
        Assert.Equal("Settled",service.Detail(orderId).Shipments.Single().SettlementStatus);
    }

    [Fact]
    public void OverpaymentDoesNotOffsetAnotherShipmentAndAllocationCapsAreAtomic()
    {
        var first=Shipment("FIRST");var second=Shipment("SECOND");
        var receipt=Receipt(500000);
        Assert.Throws<ArgumentException>(()=>service.AllocateReceipt(receipt,[new(first,400000,"First"),new(second,200000,"Second")]));
        Assert.Equal(0,service.Receipts().Single().AllocatedMinor);Assert.Equal(0,Balance(first).ConfirmedMinor);
        service.AllocateReceipt(receipt,[new(first,500000,"Excess payment requires verification")]);
        Assert.Equal("Overpaid",Balance(first).SettlementStatus);Assert.Equal(30000,Balance(first).ExcessMinor);
        Assert.Equal(470000,Balance(second).OutstandingMinor);
        var result=service.Recovery(new(CourierId:courier,AsOf:AsOf));Assert.Equal(470000,result.Totals.OutstandingMinor);
        Assert.Throws<ArgumentException>(()=>service.ConfirmBankReceipt(courier,"bank-1",BusinessRules.BusinessDate,500000,"Duplicate"));
        var other=service.SaveCourier(new(0,"Another courier","",0,0,0,3,""));
        Assert.Throws<ArgumentException>(()=>service.ConfirmBankReceipt(other,"BANK-1",BusinessRules.BusinessDate,500000,"Duplicate across couriers"));
    }

    [Fact]
    public void DeductedAndSeparatelyPaidFeesAndUnexpectedDeductions()
    {
        var id=Shipment("SEPARATE",deducted:false);
        var batch=Import(Source(Row("SEPARATE","TX","4650",delivery:"300",other:"50")));
        var row=service.StatementRows(batch).Single();Assert.True(row.RequiresReview);
        service.ApproveStatement(row.Id,id,"Reviewed unexpected charges");
        var balance=Balance(id);Assert.Equal(500000,balance.ExpectedMinor);Assert.Equal(30000,balance.SeparateFeesMinor);Assert.Equal(0,balance.WithheldFeesMinor);
        Assert.Contains("Unexpected deductions",balance.Discrepancies);Assert.True(balance.InvestigationMinor>=35000);
        service.CorrectShipmentTerms(id,true,true,true,"Delivery actually withheld");Assert.Equal(470000,Balance(id).ExpectedMinor);
    }

    [Fact]
    public void DeliveryConflictIsReviewOnlyAndDoesNotChangeOrderStatus()
    {
        var id=Shipment("STATUS",status:"Dispatched");
        var batch=Import(Source(Row("STATUS","TX","4700")));
        var row=service.StatementRows(batch).Single();Assert.True(row.RequiresReview);
        Assert.Contains("Delivery status differs",row.MatchReason);
        Assert.Throws<ArgumentException>(()=>service.ApproveBatch(batch,"Automatic"));
        service.ApproveStatement(row.Id,id,"Courier reported delivery, internal status must be reviewed");
        Assert.Equal("Dispatched",service.Shipment(id).Status);
        var balance=Balance(id);Assert.Contains("Conflicting delivery status",balance.Discrepancies);
        Assert.Equal(470000,balance.ReportedMinor);Assert.Equal(0,balance.ConfirmedMinor);
    }

    [Fact]
    public void FullyPaidShipmentWithDeliveryConflictRemainsInInvestigationFilter()
    {
        var conflict=Shipment("PAID-CONFLICT");
        var clean=Shipment("PAID-CLEAN");
        var batch=Import(Source(Row("PAID-CONFLICT","TX-1","4700",status:"Returned"),Row("PAID-CLEAN","TX-2","4700")));
        foreach(var row in service.StatementRows(batch))
            service.ApproveStatement(row.Id,row.ProposedShipmentId!.Value,"Reviewed courier remittance");
        var receipt=Receipt(940000);
        service.AllocateReceipt(receipt,[new(conflict,470000,"Bank payment"),new(clean,470000,"Bank payment")]);

        var result=service.Recovery(new(CourierId:courier,Status:"Requires investigation",AsOf:AsOf));
        var balance=Assert.Single(result.Rows);
        Assert.Equal(conflict,balance.ShipmentId);
        Assert.True(balance.RequiresInvestigation);
        Assert.Contains("Conflicting delivery status",balance.Discrepancies);
        Assert.Equal(0,balance.OutstandingMinor);
        Assert.Equal(0,balance.InvestigationMinor);
        Assert.Equal(0,result.Totals.InvestigationMinor);
        Assert.False(Balance(clean).RequiresInvestigation);
    }

    [Fact]
    public void OverdueAgingUsesDueDatesAndExactOutstanding()
    {
        var a=Shipment("AGE-1",100000,0,3);Shipment("AGE-2",200000,0,10);Shipment("AGE-3",300000,0,20);Shipment("AGE-4",400000,0,40);
        Shipment("NOT-DUE",500000,0,0);
        var receipt=Receipt(25000);service.AllocateReceipt(receipt,[new(a,25000,"Partial")]);
        var t=service.Recovery(new(CourierId:courier,AsOf:AsOf)).Totals;
        Assert.Equal(75000,t.Aging1Minor);Assert.Equal(200000,t.Aging2Minor);Assert.Equal(300000,t.Aging3Minor);Assert.Equal(400000,t.Aging4Minor);
        Assert.Equal(975000,t.OverdueMinor);Assert.Equal(1475000,t.OutstandingMinor);Assert.Equal(75000,t.PartialMinor);
    }

    [Fact]
    public void BatchRollbackAndCrossCourierGuard()
    {
        var first=Shipment("ROW-1");var second=Shipment("ROW-2");
        var batch=Import(Source(Row("ROW-1","TX-1","4700"),Row("ROW-2","TX-2","4700")));
        using(var db=Database.Open(workspace.DataPath))
        {
            var row=db.Shipments.Single(x=>x.Id==second);row.TrackingNumber="CHANGED";db.SaveChanges();
        }
        Assert.Throws<ArgumentException>(()=>service.ApproveBatch(batch,"Approve"));
        Assert.All(service.StatementRows(batch),r=>Assert.Equal("Pending",r.State));Assert.Equal(0,Balance(first).ReportedMinor);
        var other=service.SaveCourier(new(0,"Other","",0,0,0,2,""));var otherShipment=Shipment("OTHER",company:other);
        Assert.Throws<ArgumentException>(()=>service.ApproveStatement(service.StatementRows(batch)[0].Id,otherShipment,"Wrong courier"));
        Assert.Throws<ArgumentException>(()=>service.AllocateReceipt(Receipt(1000),[new(otherShipment,1000,"Wrong courier")]));
    }

    [Fact]
    public void ReversalsAndExpectedCorrectionsRetainAuditAndBankDistinction()
    {
        var id=Shipment("REV");
        var batch=Import(Source(Row("REV","TX","4700")));service.ApproveBatch(batch,"Reviewed");
        var receipt=Receipt(470000);service.AllocateReceipt(receipt,[new(id,470000,"Bank matched")]);
        service.ReverseBatch(batch,"Statement corrected");Assert.Equal(0,Balance(id).ReportedMinor);Assert.Equal(470000,Balance(id).ConfirmedMinor);
        service.ApproveStatement(service.StatementRows(batch).Single().Id,id,"Corrected review");
        var allocation=service.Allocations(receipt).Single();service.ReverseAllocation(allocation.Id,"Allocation correction");
        Assert.Equal(0,Balance(id).ConfirmedMinor);Assert.Equal(470000,service.Receipts().Single().AvailableMinor);
        service.AllocateReceipt(receipt,[new(id,470000,"Corrected allocation")]);service.ReverseReceipt(receipt,"Receipt amount correction");
        Assert.Equal(0,Balance(id).ConfirmedMinor);Assert.Equal(470000,Balance(id).ReportedMinor);Assert.True(service.Receipts().Single().Reversed);
        Assert.Throws<ArgumentException>(()=>service.ReverseReceipt(receipt,"Duplicate reversal"));
        var replacement=Receipt(460000);Assert.NotEqual(receipt,replacement);
        var adjustment=service.AdjustExpected(id,-10000,"Agreed deduction");Assert.Equal(460000,Balance(id).ExpectedMinor);
        service.ReverseExpectedAdjustment(adjustment,"Correction withdrawn");Assert.Equal(470000,Balance(id).ExpectedMinor);
        Assert.Throws<ArgumentException>(()=>service.ReverseExpectedAdjustment(adjustment,"Duplicate reversal"));
        Assert.Equal(2,service.ExpectedAdjustments(id).Count);
    }

    [Fact]
    public void CollectionAndAdjustmentRecordsAndToleranceAreExact()
    {
        var id=Shipment("PENNY",100001,0);
        service.SaveTerms(new(courier,true,true,true,1));
        var collection=Import(Source(Row("PENNY","COL","","1000.01","0")),ReconciliationRules.Collection);
        service.ApproveBatch(collection,"Collection reviewed");Assert.Equal(0,Balance(id).ReportedMinor);
        var remittance=Import(Source(Row("PENNY","TX","1000.01","1000.01","0")));service.ApproveBatch(remittance,"Payment reviewed");
        var correction=Import(Source(Row("PENNY","ADJ","-0.01","","0")),ReconciliationRules.Adjustment);
        var correctionRow=service.StatementRows(correction).Single();
        Assert.True(correctionRow.RequiresReview);
        service.ApproveStatement(correctionRow.Id,id,"Adjustment reviewed");
        var row=Balance(id);Assert.Equal(100000,row.ReportedMinor);Assert.Equal(100001,row.ExpectedMinor);Assert.Equal(100001,row.OutstandingMinor);
        Assert.Contains("within tolerance",row.Discrepancies);
    }

    [Fact]
    public void SignedAdjustmentWithinRemittanceFileRequiresReviewAndIsNotDoubleCounted()
    {
        var id=Shipment("MIXED");
        var batch=Import(Source(Row("MIXED","TX1","4700"),Row("MIXED","TX2","-25","","0")));
        var rows=service.StatementRows(batch);Assert.Equal(ReconciliationRules.Adjustment,rows[1].StatementType);Assert.True(rows[1].RequiresReview);
        Assert.Equal(1,service.ApproveBatch(batch,"Reviewed remittance"));
        service.ApproveStatement(rows[1].Id,id,"Reviewed adjustment in mixed statement");
        Assert.Equal(467500,Balance(id).ReportedMinor);Assert.Equal(0,Balance(id).ConfirmedMinor);
        var duplicate=Import(Source(Row("MIXED","TX2","-25","","0")),ReconciliationRules.Adjustment);
        Assert.Equal("Duplicate",service.StatementRows(duplicate).Single().State);
    }

    [Fact]
    public void InvalidExcelCsvAndProfiles()
    {
        var bad=Path.Combine(root,"bad.xlsx");File.WriteAllText(bad,"not an Excel archive");
        Assert.ThrowsAny<Exception>(()=>StatementFiles.Read(bad,TestContext.Current.CancellationToken));
        var csv=Path.Combine(root,"bad.csv");File.WriteAllText(csv,string.Join(",",Fields)+Environment.NewLine+"bad,row");
        var preview=Preview(StatementFiles.Read(csv,TestContext.Current.CancellationToken));Assert.Equal("Invalid",preview.Records.Single().State);
        var excel=Path.Combine(root,"formula.xlsx");
        using(var book=new XLWorkbook())
        {
            var sheet=book.AddWorksheet("Data");for(var i=0;i<Fields.Length;i++)sheet.Cell(1,i+1).Value=Fields[i];
            var row=Row("X","TX","4700");for(var i=0;i<row.Length;i++)sheet.Cell(2,i+1).Value=row[i];sheet.Cell(2,11).FormulaA1="1+1";book.SaveAs(excel);
        }
        Assert.Equal("Invalid",Preview(StatementFiles.Read(excel,TestContext.Current.CancellationToken)).Records.Single().State);
        var source=Source(Row("X","TX","4700"));service.SaveMapping(courier,ReconciliationRules.Remittance,"My profile",source,Mapping,"dd/MM/yyyy");
        var profile=BusinessOperations.ReadMapping(service.Mappings(courier,ReconciliationRules.Remittance).Single());
        Assert.Equal("dd/MM/yyyy",profile.DateFormat);Assert.Equal("Tracking number",profile.Headers["Tracking number"]);
    }

    [Fact]
    public void SyntheticAcceptanceExampleExactAmounts()
    {
        Assert.Throws<ArgumentException>(()=>service.CreateSyntheticReconciliationExample());
        var demoRoot=Path.Combine(root,"demo");var demo=new LocalWorkspace(demoRoot);
        demo.Setup(new("Demo","Owner","","","en","Light",Path.Combine(root,"backup")),"Demo",true);
        var operations=new BusinessOperations(demo);var id=operations.CreateSyntheticReconciliationExample();
        var result=operations.Recovery(new(CourierId:id));
        Assert.Equal(1315000L,result.Totals.ExpectedMinor);Assert.Equal(720000L,result.Totals.ConfirmedMinor);Assert.Equal(595000L,result.Totals.OutstandingMinor);
        Assert.Equal(35000L,result.Rows.Single(r=>r.Tracking=="SYNTH-B").OutstandingMinor);
        Assert.Equal(560000L,result.Rows.Single(r=>r.Tracking=="SYNTH-C").OutstandingMinor);
        Assert.Equal(id,operations.CreateSyntheticReconciliationExample());Assert.Equal(3,operations.Recovery(new(CourierId:id)).Rows.Count);
    }

    [Fact]
    public void LegacyVersionThreePaymentRemainsUnverifiedAfterUpgrade()
    {
        var legacyRoot=Path.Combine(root,"version-three");Directory.CreateDirectory(legacyRoot);
        var path=Path.Combine(legacyRoot,"business.sqlite");
        using(var connection=new SqliteConnection($"Data Source={path};Foreign Keys=True"))
        {
            connection.Open();using var command=connection.CreateCommand();
            foreach(var (version,name) in new[]{(1,"001_Initial.sql"),(2,"002_BusinessOperations.sql"),(3,"003_CustomerAddresses.sql")})
            {
                using var stream=typeof(Database).Assembly.GetManifestResourceStream("CODGuard.Infrastructure.Migrations."+name)!;
                using var reader=new StreamReader(stream);command.CommandText=reader.ReadToEnd();command.ExecuteNonQuery();
                command.CommandText=$"INSERT INTO SchemaVersions(Version,CreatedUtc,UpdatedUtc) VALUES({version},'2026-01-01','2026-01-01')";command.ExecuteNonQuery();
            }
            command.CommandText="""
                INSERT INTO Customers(Name,Phone,Address,CreatedUtc,UpdatedUtc) VALUES('Legacy buyer','0711111111','','2026-01-01','2026-01-01');
                INSERT INTO CourierCompanies(Name,Contact,CreatedUtc,UpdatedUtc) VALUES('Legacy Courier','','2026-01-01','2026-01-01');
                INSERT INTO Orders(CustomerId,OrderNumber,Status,CreatedUtc,UpdatedUtc) VALUES(1,'OLD-1','Delivered','2026-01-01','2026-01-01');
                INSERT INTO Shipments(OrderId,CourierCompanyId,TrackingNumber,Status,CodAmountMinor,CreatedUtc,UpdatedUtc) VALUES(1,1,'OLD-TRACK','Delivered',50000,'2026-01-01','2026-01-01');
                INSERT INTO SettlementPayments(CourierCompanyId,Reference,AmountMinor,CreatedUtc,UpdatedUtc) VALUES(1,'OLD-PAYMENT',20000,'2026-01-01','2026-01-01');
                INSERT INTO SettlementAllocations(SettlementPaymentId,ShipmentId,AmountMinor,CreatedUtc,UpdatedUtc) VALUES(1,1,20000,'2026-01-01','2026-01-01');
                """;
            command.ExecuteNonQuery();
        }
        var upgraded=new LocalWorkspace(legacyRoot);var oldService=new BusinessOperations(upgraded);
        using var db=Database.Open(path);Assert.Equal(Database.CurrentVersion,db.SchemaVersions.Max(x=>x.Version));
        Assert.Equal(20000,db.SettlementAllocations.Single().AmountMinor);
        var row=oldService.Recovery(new()).Rows.Single();Assert.Equal(20000,row.LegacyRecordedMinor);
        Assert.Equal(0,row.ConfirmedMinor);Assert.Equal(50000,row.OutstandingMinor);
    }

    [Fact]
    public void LargeStatementPreviewAndImport()
    {
        const int size=10000;
        using(var db=Database.Open(workspace.DataPath))
        {
            var order=new Order{CustomerId=customer,OrderNumber="LARGE-TEST",Status="Delivered",OrderDate=AsOf,Managed=false};
            db.Orders.Add(order);db.SaveChanges();
            db.Shipments.AddRange(Enumerable.Range(0,size).Select(i=>new Shipment{OrderId=order.Id,CourierCompanyId=courier,
                TrackingNumber=$"LARGE-{i:D5}",Status="Delivered",CodAmountMinor=10000,DeliveredUtc=AsOf,SettlementDueUtc=AsOf.AddDays(3)}));
            db.SaveChanges();
        }
        var path=Path.Combine(root,"large.csv");
        using(var writer=new StreamWriter(path))
        {
            writer.WriteLine(string.Join(",",Fields));
            for(var i=0;i<size;i++)writer.WriteLine(string.Join(",",Row($"LARGE-{i:D5}",$"TX-{i:D5}","100","100","0")));
        }
        var timer=Stopwatch.StartNew();var source=StatementFiles.Read(path,TestContext.Current.CancellationToken);var preview=Preview(source);
        var previewMs=timer.ElapsedMilliseconds;Assert.Equal(size,preview.AutoMatched);
        timer.Restart();var batch=service.ImportStatement(preview,TestContext.Current.CancellationToken);var importMs=timer.ElapsedMilliseconds;
        Assert.Equal(size,service.StatementRows(batch).Count);
        timer.Restart();Assert.Equal(size,service.ApproveBatch(batch,"Bulk verified synthetic test"));var approvalMs=timer.ElapsedMilliseconds;
        timer.Restart();var recovery=service.Recovery(new(CourierId:courier,AsOf:AsOf));var recoveryMs=timer.ElapsedMilliseconds;
        Assert.Equal(size,recovery.Rows.Count);Assert.Equal(100000000L,recovery.Totals.ReportedMinor);Assert.Equal(0,recovery.Totals.ConfirmedMinor);
        output.WriteLine($"PHASE3_BENCHMARK CSV {size} rows: preview={previewMs} ms, import={importMs} ms, approve={approvalMs} ms, recovery={recoveryMs} ms");
    }

    [Fact]
    public void LargeExcelStatementPreviewAndImport()
    {
        const int size=2000;
        using(var db=Database.Open(workspace.DataPath))
        {
            var order=new Order{CustomerId=customer,OrderNumber="LARGE-EXCEL",Status="Delivered",OrderDate=AsOf};
            db.Orders.Add(order);db.SaveChanges();
            db.Shipments.AddRange(Enumerable.Range(0,size).Select(i=>new Shipment{OrderId=order.Id,CourierCompanyId=courier,
                TrackingNumber=$"EXCEL-{i:D5}",Status="Delivered",CodAmountMinor=10001,DeliveredUtc=AsOf}));
            db.SaveChanges();
        }
        var path=Path.Combine(root,"large.xlsx");
        using(var book=new XLWorkbook())
        {
            var sheet=book.AddWorksheet("Synthetic");for(var i=0;i<Fields.Length;i++)sheet.Cell(1,i+1).Value=Fields[i];
            for(var i=0;i<size;i++)
            {
                var row=Row($"EXCEL-{i:D5}",$"EXCEL-TX-{i:D5}","100.01","100.01","0");
                for(var j=0;j<row.Length;j++)sheet.Cell(i+2,j+1).Value=row[j];
            }
            book.SaveAs(path);
        }
        var timer=Stopwatch.StartNew();var preview=Preview(StatementFiles.Read(path,TestContext.Current.CancellationToken));var previewMs=timer.ElapsedMilliseconds;
        Assert.Equal(size,preview.AutoMatched);
        timer.Restart();var batch=service.ImportStatement(preview,TestContext.Current.CancellationToken);var importMs=timer.ElapsedMilliseconds;
        Assert.Equal(size,service.StatementRows(batch).Count);
        output.WriteLine($"PHASE3_BENCHMARK XLSX {size} rows: preview={previewMs} ms, import={importMs} ms");
    }

    public void Dispose(){SqliteConnection.ClearAllPools();if(Directory.Exists(root))Directory.Delete(root,recursive:true);}
}
