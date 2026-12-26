using System.Diagnostics;
using System.Globalization;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CODGuard.Tests;

public sealed class ReleaseWorkflowTests(ITestOutputHelper log) : IDisposable
{
    private readonly string root=Path.Combine(Path.GetTempPath(),"CODGuardReleaseQA",Guid.NewGuid().ToString("N"));

    [Fact]
    public void LargeIsolatedWorkspaceReconcilesAndSurvivesBackupAndRestart()
    {
        var date=BusinessRules.BusinessDate;
        var clock=Stopwatch.StartNew();
        var path=Path.Combine(root,"workspace");
        var workspace=new LocalWorkspace(path);
        Assert.Null(workspace.Load());
        workspace.Setup(new("SYNTHETIC RELEASE QA","Test owner","","","en","Light",Path.Combine(root,"backup")),"Synthetic A",false);
        var initialization=clock.Elapsed;
        var service=new BusinessOperations(workspace);
        var couriers=new[]{service.Couriers().Single().Id,
            service.SaveCourier(new(0,"Synthetic B","",100,50,20,7,"")),
            service.SaveCourier(new(0,"Synthetic C","",100,50,20,14,""))};
        var now=DateTime.UtcNow;
        var delivered=DateTime.SpecifyKind(date.AddHours(6),DateTimeKind.Utc);
        clock.Restart();
        using(var db=Database.Open(workspace.DataPath))
        using(var transaction=db.Database.BeginTransaction())
        {
            for(int i=1;i<=1000;i++)
                db.Customers.Add(new Customer{Id=i,Name=$"Synthetic buyer {i}",Phone=$"077{i:0000000}",NormalizedPhone=$"+9477{i:0000000}",Address="Synthetic address"});
            for(int i=1;i<=500;i++)
                db.Products.Add(new Product{Id=i,Sku=$"SYN-SKU-{i}",Name=$"Synthetic product {i}",UnitCostMinor=40000,UnitPriceMinor=100000,Active=true});
            db.SaveChanges();db.ChangeTracker.Clear();
            for(int start=1;start<=10000;start+=500)
            {
                for(int i=start;i<start+500;i++)
                {
                    var outcome=(i-1)%4;
                    bool returned=outcome==2,paidDelivery=outcome<2;
                    var orderStatus=returned?"Returned":paidDelivery?"Delivered":"Processing";
                    var shipmentStatus=returned?"Returned":paidDelivery?"Delivered":"Dispatched";
                    var item=(i-1)%500+1;
                    db.Orders.Add(new Order{Id=i,CustomerId=(i-1)%1000+1,OrderNumber=$"SYN-{i}",OrderDate=date,CustomerName="Synthetic buyer",
                        Status=orderStatus,Managed=true,Channel="Facebook",AdvanceMinor=5000,DiscountMinor=5000,DeliveryChargeMinor=10000});
                    db.OrderItems.Add(new OrderItem{Id=i,OrderId=i,ProductId=item,Quantity=1,Sku=$"SYN-SKU-{item}",ProductName=$"Synthetic product {item}",UnitPriceMinor=100000,UnitCostMinor=40000});
                    db.Shipments.Add(new Shipment{Id=i,OrderId=i,CourierCompanyId=couriers[((i-1)/4)%3],TrackingNumber=$"SYN-TRACK-{i}",Status=shipmentStatus,
                        DispatchedUtc=delivered.AddDays(-10),DeliveredUtc=paidDelivery?delivered:null,ReturnedUtc=returned?delivered:null,
                        SettlementDueUtc=paidDelivery?delivered.AddDays(-3):null,CodAmountMinor=100000,DeliveryChargeMinor=10000,ReturnChargeMinor=5000,CodFeeMinor=2000});
                    db.ShipmentLines.Add(new ShipmentLine{ShipmentId=i,OrderItemId=i,Quantity=1});
                    if(returned)
                    {
                        db.Returns.Add(new ParcelReturn{ShipmentId=i,Reason="Synthetic failed delivery",ReturnDate=date,ReturnFeeMinor=5000,PackagingMinor=2000,RefundMinor=5000,RefundDate=date});
                        var unsellable=((i-1)/4)%2==0;
                        db.ReturnLineInspections.Add(new ReturnLineInspection{ShipmentId=i,ProductId=item,Unsellable=unsellable?1:0,Sellable=unsellable?0:1});
                    }
                }
                db.SaveChanges();db.ChangeTracker.Clear();
            }
            for(int i=0;i<100;i++)
                db.Expenses.Add(new Expense{Category="Miscellaneous",Description=$"Synthetic expense {i}",AmountMinor=1000,ExpenseDate=date,Paid=true,PaidDate=date});
            db.SaveChanges();transaction.Commit();
        }
        var seed=clock.Elapsed;
        Assert.Equal(new DashboardSummary(10000,10000,3,1000),workspace.Summary());
        Assert.Equal(500,service.Products().Count);
        Assert.Equal(50,service.Orders(new(Page:199)).Rows.Count);

        var sheet=Path.Combine(root,"synthetic-statement.csv");
        var day=date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        File.WriteAllLines(sheet,[string.Join(',',StatementFiles.Fields),$"SYN-TRACK-1,,,{day},Delivered,1000,100,0,20,0,880,{day},SYN-TX-1",
            $"SYN-TRACK-2,,,{day},Delivered,1000,100,0,20,0,400,{day},SYN-TX-2",$"UNKNOWN,,,{day},Delivered,1000,100,0,20,0,invalid,{day},SYN-INVALID"]);
        var source=StatementFiles.Read(sheet,TestContext.Current.CancellationToken);
        var mapping=StatementFiles.Fields.Select((name,index)=>(name,index)).ToDictionary(x=>x.name,x=>x.index);
        var preview=service.Preview(source,couriers[0],ReconciliationRules.Remittance,mapping,"yyyy-MM-dd",TestContext.Current.CancellationToken);
        Assert.Equal(1,preview.AutoMatched);
        Assert.Contains(preview.Records,row=>row.State=="Invalid");
        var batch=service.ImportStatement(preview,TestContext.Current.CancellationToken);
        Assert.Throws<ArgumentException>(()=>service.ImportStatement(preview,TestContext.Current.CancellationToken));
        Assert.Equal(1,service.ApproveBatch(batch,"Synthetic full settlement"));
        var partial=service.StatementRows(batch).Single(row=>row.TransactionReference=="SYN-TX-2");
        service.ApproveStatement(partial.Id,2,"Synthetic partial settlement");
        var receipt=service.ConfirmBankReceipt(couriers[0],"SYN-BANK",date,128000,"Synthetic bank confirmation");
        service.AllocateReceipt(receipt,[new(1,88000,"Full"),new(2,40000,"Partial")]);
        Assert.Throws<ArgumentException>(()=>service.ConfirmBankReceipt(couriers[1],"syn-bank",date,128000,"Duplicate"));

        var range=new FinancePeriod(date,date);
        clock.Restart();var report=service.Finance(range);var finance=clock.Elapsed;
        long gross=5000L*(105000-40000),deliveryFees=5000L*12000;
        long returnLoss=2500L*17000+1250L*40000;
        var expectedCash=10000L*5000+128000;
        Assert.Equal(5000L*105000,report.Summary.NetSalesMinor);
        Assert.Equal(gross,report.Summary.GrossMinor);
        Assert.Equal(returnLoss,report.Summary.ReturnLossMinor);
        Assert.Equal(gross-deliveryFees-returnLoss-100L*1000,report.Summary.OperatingMinor);
        Assert.Equal(expectedCash,report.Summary.CashInMinor);
        Assert.Equal(2500L*5000+100L*1000,report.Summary.CashOutMinor);
        Assert.Equal(5000L*88000-128000,report.Summary.OutstandingMinor);
        Assert.Equal(128000,report.Recovery.Totals.ReportedMinor);

        var sku=service.SaveProduct(new(0,"SYN-WORKFLOW","Synthetic workflow product","","","",400,1000,0,true,null));
        service.AdjustStock(sku,"Opening Stock",8,"");
        var order=service.SaveDraft(new(0,date,1,"Synthetic buyer","0770000001","Synthetic address","Colombo","Colombo","Facebook","COD",50,100,100,50,"",[new(sku,1,1000)]));
        var shipment=service.Reserve(order,couriers[0],100,50,20,"SYN-REAL-WORKFLOW");
        service.Transition(shipment,"Dispatched");service.Transition(shipment,"Return In Transit");
        service.SaveReturn(new(shipment,date,"Synthetic refused","SYN-RETURN",10000,5000,2000,5000,0,"Inspected, unsellable","",[new(sku,0,0,0,0,1)],"Synthetic QA"));
        Assert.Equal(57000,service.ReturnDetails(shipment).LossMinor);
        Assert.Equal(7,service.Stock().Single(x=>x.ProductId==sku).OnHand);

        var backups=new WorkspaceBackup(workspace);var backupDirectory=Path.Combine(root,"backup");
        clock.Restart();var backup=backups.Create(backupDirectory);var backupTime=clock.Elapsed;
        var snapshot=backups.Preview(backup,"");Assert.Equal(10001,snapshot.Orders);
        service.ReverseReceipt(receipt,"Synthetic change before restore");
        clock.Restart();var safety=backups.Restore(backup,"",backupDirectory,snapshot.Fingerprint);var restore=clock.Elapsed;
        Assert.True(File.Exists(safety));
        clock.Restart();var reopened=new LocalWorkspace(path);Assert.Equal(10001,reopened.Summary().Orders);var reopen=clock.Elapsed;
        Assert.Equal(expectedCash+5000,new BusinessOperations(reopened).Finance(range).Summary.CashInMinor);
        log.WriteLine($"RELEASE_BENCHMARK initialization_ms={initialization.TotalMilliseconds:F0} seed_ms={seed.TotalMilliseconds:F0} analytics_ms={finance.TotalMilliseconds:F0} backup_ms={backupTime.TotalMilliseconds:F0} restore_ms={restore.TotalMilliseconds:F0} reopen_ms={reopen.TotalMilliseconds:F0}");
    }

    [Fact]
    public void CancellationBetweenRowsRollsBackEarlierAcceptedRows()
    {
        var workspace=new LocalWorkspace(root);
        workspace.Setup(new("SYN QA","Owner","","","en","Light",Path.Combine(root,"backup")),"",false);
        var service=new BusinessOperations(workspace);
        using var cancellation=new CancellationTokenSource();
        var rows=new CancelOnSecondRow(cancellation);
        var header=Spreadsheets.Fields("Customers");
        var mapping=header.Select((name,index)=>(name,index)).ToDictionary(x=>x.name,x=>x.index);
        Assert.Throws<OperationCanceledException>(()=>service.Import("Customers",new(header,rows),mapping,false,cancellation.Token));
        Assert.Empty(service.Customers());
    }

    private sealed class CancelOnSecondRow(CancellationTokenSource cancellation):IReadOnlyList<ImportRow>
    {
        public int Count=>2;
        public ImportRow this[int i]=>new(i+2,i==0?["One","0771234567","","Street","Colombo","Colombo",""]:
            ["Two","0771234568","","Street","Colombo","Colombo",""]);
        public IEnumerator<ImportRow> GetEnumerator()
        {
            yield return this[0];
            cancellation.Cancel();
            yield return this[1];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if(Directory.Exists(root))Directory.Delete(root,true);
    }
}
