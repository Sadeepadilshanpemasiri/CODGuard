using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CODGuard.Tests;

public sealed class FinanceTests : IDisposable
{
    private readonly string root=Path.Combine(Path.GetTempPath(),"CODGuardTests",Guid.NewGuid().ToString("N"));
    private readonly LocalWorkspace workspace;
    private readonly BusinessOperations service;
    private readonly long customer,product,courier;
    private DateTime Today=>BusinessRules.BusinessDate;
    private FinancePeriod Period=>new(Today,Today);
    public FinanceTests()
    {
        workspace=new LocalWorkspace(root);
        workspace.Setup(new("Finance QA","Owner","","","en","Light",Path.Combine(root,"backup")),"QA Courier",false);
        service=new BusinessOperations(workspace);courier=service.Couriers().Single().Id;
        customer=service.SaveCustomer(new(0,"Buyer","0711234567","","Road","Colombo","Colombo",""));
        product=service.SaveProduct(new(0,"QA-PRODUCT","QA Item","","","",900,1500,0,true,null));
        service.AdjustStock(product,"Opening Stock",10,"");
    }
    private (long Order,long Shipment) Dispatch(decimal advance=400,DateTime? date=null)
    {
        var order=service.SaveDraft(new(0,date??Today,customer,"Buyer","0711234567","Road","Colombo","Colombo","Facebook","COD",
            100,200,300,advance,"",[new(product,1,1500)]));
        var shipment=service.Reserve(order,courier,300,150,50,"");
        service.Transition(shipment,"Dispatched");
        return (order,shipment);
    }
    private ExpenseInput Expense(string category,long amount,long? order=null,long? shipment=null,bool paid=true,bool covers=false,DateTime? date=null,string reference="EXP-1")=>
        new(0,date??Today,category,"Recorded evidence",amount,reference,order,shipment,paid,covers,"",null,"Recorded");
    private FinanceSummary Summary()=>service.Finance(Period).Summary;
    private ReturnInput Return(long shipment,ReturnInspectionInput inspection,long refund=0)=>
        new(shipment,Today,"Delivery refused","RETURN-1",30000,15000,5000,refund,0,"Inspected","",[inspection],"Return assessment");
    [Fact]
    public void GrossAndOperatingProfitUseHistoricalCostsAndSeparateCash()
    {
        var (order,shipment)=Dispatch();
        service.Transition(shipment,"Delivered");
        service.SaveProduct(new(product,"QA-PRODUCT","Changed item","","","",2000,3000,0,true,null));
        service.SaveExpense(Expense("Facebook advertising",10000,order));
        var before=service.Finance(Period);var s=before.Summary;
        Assert.Equal(160000,s.CompletedSalesMinor);Assert.Equal(10000,s.DiscountsMinor);Assert.Equal(20000,s.DeliveryRevenueMinor);
        Assert.Equal(90000,s.CogsMinor);Assert.Equal(70000,s.GrossMinor);Assert.Equal(35000,s.CourierMinor);Assert.Equal(25000,s.OperatingMinor);
        Assert.Equal(40000,s.CashInMinor);Assert.Equal(85000,s.OutstandingMinor);
        Assert.Equal(25000,before.Products.Single().ContributionMinor);
        Assert.Equal(16m,before.Channels.Single().LinkedRevenuePerAdSpend);
        var receipt=service.ConfirmBankReceipt(courier,"BANK-1",Today,85000,"Verified bank");
        service.AllocateReceipt(receipt,[new(shipment,85000,"Full confirmed")]);
        var settled=Summary();
        Assert.Equal(125000,settled.CashInMinor);Assert.Equal(0,settled.OutstandingMinor);Assert.Equal(25000,settled.OperatingMinor);
        service.ReverseReceipt(receipt,"Receipt correction");
        Assert.Equal(40000,Summary().CashInMinor);Assert.Equal(85000,Summary().OutstandingMinor);
    }
    [Fact]
    public void SeparatelyPaidCourierCostsAreCountedOnce()
    {
        service.SaveTerms(new(courier,false,false,false,0));
        var (order,shipment)=Dispatch();service.Transition(shipment,"Delivered");
        var input=Expense("Courier charges paid separately",35000,order,shipment);
        var id=service.SaveExpense(input);
        var s=Summary();Assert.Equal(35000,s.CourierMinor);Assert.Equal(0,s.OperatingExpensesMinor);Assert.Equal(35000,s.OperatingMinor);
        Assert.Equal(35000,s.CashOutMinor);Assert.True(service.ExpenseRows(Period).Single().CoversRecordedCost);
        Assert.Throws<ArgumentException>(()=>service.SaveExpense(input with {Reference="EXP-2"}));
        service.ReverseExpense(id,"Payment record duplicated");
        Assert.Equal(35000,Summary().OperatingMinor);Assert.Equal(0,Summary().CashOutMinor);
    }
    [Theory]
    [InlineData(true,50000,0,90000,10)]
    [InlineData(false,140000,90000,0,9)]
    public void ReturnLossMatchesExactAcceptanceExamples(bool sellable,long loss,long writeOff,long recovered,int stock)
    {
        var (_,shipment)=Dispatch();service.Transition(shipment,"Return In Transit");
        service.SaveReturn(Return(shipment,new(product,sellable?1:0,0,0,0,sellable?0:1),20000));
        var r=service.ReturnDetails(shipment);var s=Summary();
        Assert.Equal(loss,r.LossMinor);Assert.Equal(loss,s.ReturnLossMinor);Assert.Equal(50000,r.DirectCashCostsMinor);
        Assert.Equal(writeOff,r.WrittenOffMinor);Assert.Equal(recovered,r.RecoveredMinor);
        Assert.Equal(0,s.CompletedSalesMinor);Assert.Equal(0,s.CogsMinor);Assert.Equal(-loss,s.OperatingMinor);
        Assert.Equal(20000,s.RefundsMinor);Assert.Equal(20000,s.CashOutMinor);Assert.Equal(40000,s.CashInMinor);
        Assert.Equal(stock,service.Stock().Single().OnHand);
        Assert.Equal(-loss,service.Finance(Period).Products.Single().ContributionMinor);
    }
    [Fact]
    public void PendingInspectionCanRestockOnlyOnceAndHistoryIsRetained()
    {
        var (_,shipment)=Dispatch();service.Transition(shipment,"Return In Transit");
        Assert.Throws<ArgumentException>(()=>service.SaveReturn(Return(shipment,new(product,1,0,0,1,0))));
        Assert.Equal("Return In Transit",service.Shipment(shipment).Status);
        var pending=Return(shipment,new(product,0,0,0,1,0));service.SaveReturn(pending);
        Assert.Equal(9,service.Stock().Single().OnHand);Assert.Equal(90000,service.ReturnDetails(shipment).PendingMinor);
        Assert.Contains(service.Finance(Period).Insights,x=>x.Title.Contains("inspection"));
        var assessed=pending with {Inspections=[new(product,1,0,0,0,0)],AuditReason="Inspection complete"};
        service.SaveReturn(assessed);service.SaveReturn(assessed);
        Assert.Equal(10,service.Stock().Single().OnHand);Assert.Equal(0,service.ReturnDetails(shipment).PendingMinor);
        service.SaveReturn(pending with {AuditReason="Reopen inspection after quality correction"});
        Assert.Equal(9,service.Stock().Single().OnHand);
        Assert.Equal(90000,service.ReturnDetails(shipment).PendingMinor);
        Assert.Equal(4,service.FinanceHistory("Return",shipment).Count);
    }
    [Fact]
    public void DamagedInventoryRemainsUnresolvedUntilRepairedOrWrittenOff()
    {
        var (_,shipment)=Dispatch();service.Transition(shipment,"Return In Transit");
        var damaged=Return(shipment,new(product,0,1,0,0,0));service.SaveReturn(damaged);
        Assert.Equal(50000,Summary().ReturnLossMinor);Assert.Equal(90000,Summary().PendingInventoryMinor);
        Assert.Equal(9,service.Stock().Single().OnHand);
        service.SaveReturn(damaged with {Inspections=[new(product,0,0,0,0,1)],AuditReason="Item confirmed irreparable"});
        Assert.Equal(140000,Summary().ReturnLossMinor);Assert.Equal(0,Summary().PendingInventoryMinor);
        service.SaveReturn(damaged with {Inspections=[new(product,1,0,0,0,0)],RepairMinor=10000,AuditReason="Successful reconditioning and inspection"});
        Assert.Equal(60000,Summary().ReturnLossMinor);Assert.Equal(90000,Summary().RecoveredMinor);Assert.Equal(10,service.Stock().Single().OnHand);
    }
    [Fact]
    public void ExpenseEditsDuplicatesAttachmentsAndReversal()
    {
        var data=new byte[]{1,2,3};
        var input=Expense("Rent",10000) with {AttachmentName="receipt.pdf",Attachment=data};
        var id=service.SaveExpense(input);
        Assert.Throws<ArgumentException>(()=>service.SaveExpense(input));
        Assert.Equal(data,service.ExpenseAttachment(id).Data);
        service.SaveExpense(input with {Id=id,AmountMinor=12500,Reason="Corrected invoice amount"});
        Assert.Equal(12500,Summary().OperatingExpensesMinor);Assert.Equal(2,service.FinanceHistory("Expense",id).Count);
        service.ReverseExpense(id,"Incorrect expense");Assert.Equal(0,Summary().OperatingExpensesMinor);
        Assert.True(service.ExpenseRows(Period).Single().Voided);Assert.Equal(3,service.FinanceHistory("Expense",id).Count);
    }
    [Fact]
    public void SalesRefundReducesRevenueAndCashButReturnedRefundDoesNotDoubleCount()
    {
        var (order,shipment)=Dispatch();service.Transition(shipment,"Delivered");
        var id=service.SaveExpense(Expense("Customer refund",10000,order));
        var s=Summary();Assert.Equal(150000,s.NetSalesMinor);Assert.Equal(60000,s.GrossMinor);Assert.Equal(25000,s.OperatingMinor);
        Assert.Equal(10000,s.CashOutMinor);Assert.Equal(0,s.OperatingExpensesMinor);
        service.ReverseExpense(id,"Refund reversed");Assert.Equal(160000,Summary().NetSalesMinor);
    }
    [Fact]
    public void EmptyAndInclusiveDateRangesAndUnavailableRatios()
    {
        var empty=service.Finance(Period);
        Assert.Equal(0,empty.Summary.OperatingMinor);Assert.Null(empty.Summary.ReturnRate);Assert.Null(empty.Summary.AverageOrderMinor);
        Assert.Empty(empty.Couriers);Assert.Empty(empty.Transactions);
        service.SaveExpense(Expense("Rent",10000,date:Today.AddDays(-1),reference:"BEFORE"));
        service.SaveExpense(Expense("Utilities",20000,date:Today,reference:"TODAY"));
        Assert.Equal(20000,Summary().OperatingExpensesMinor);
        Assert.Equal(30000,service.Finance(new(Today.AddDays(-1),Today)).Summary.OperatingExpensesMinor);
        Assert.Throws<ArgumentException>(()=>service.Finance(new(Today,Today.AddDays(-1))));
    }
    [Fact]
    public void PhaseTwoReturnMovementsKeepHistoricalDisposition()
    {
        var (_,shipment)=Dispatch();service.Transition(shipment,"Return In Transit");
        service.Transition(shipment,"Returned","Restocked","Inspected in Orders");
        Assert.Equal(90000,service.ReturnDetails(shipment).RecoveredMinor);
        Assert.Equal(45000,Summary().ReturnLossMinor);
        service.SaveReturn(Return(shipment,new(product,1,0,0,0,0)));
        Assert.Equal(10,service.Stock().Single().OnHand);Assert.Equal(50000,Summary().ReturnLossMinor);
    }
    [Fact]
    public void PreviouslyDeliveredReturnPreservesCodEvidenceAndRecognizesOnlyReturnLoss()
    {
        var (_,shipment)=Dispatch();service.Transition(shipment,"Delivered");
        service.Transition(shipment,"Return In Transit",note:"Customer requested return");
        Assert.Equal(160000,Summary().CompletedSalesMinor);
        var receipt=service.ConfirmBankReceipt(courier,"BANK-RETURN",Today,85000,"Confirmed remittance");
        service.AllocateReceipt(receipt,[new(shipment,85000,"Bank received before return")]);
        service.SaveReturn(Return(shipment,new(product,1,0,0,0,0),160000));
        var summary=Summary();
        Assert.Equal(0,summary.CompletedSalesMinor);Assert.Equal(0,summary.CogsMinor);
        Assert.Equal(55000,summary.ReturnLossMinor);Assert.Equal(125000,summary.CashInMinor);Assert.Equal(160000,summary.CashOutMinor);
        var balance=service.Recovery(new()).Rows.Single(r=>r.ShipmentId==shipment);
        Assert.Equal(70000,balance.ExpectedMinor);Assert.Equal(85000,balance.ConfirmedMinor);Assert.Equal(15000,balance.ExcessMinor);
    }
    [Fact]
    public void CashPaymentsUseActualPaidDateSeparatelyFromExpenseDate()
    {
        service.SaveExpense(Expense("Rent",10000,date:Today.AddDays(-1)) with {PaidDate=Today});
        Assert.Equal(0,Summary().OperatingExpensesMinor);Assert.Equal(10000,Summary().CashOutMinor);
        var prior=service.Finance(new(Today.AddDays(-1),Today.AddDays(-1))).Summary;
        Assert.Equal(10000,prior.OperatingExpensesMinor);Assert.Equal(0,prior.CashOutMinor);
    }
    [Fact]
    public void VersionFourExpenseMigratesWithoutInventingPayment()
    {
        var path=Path.Combine(root,"legacy-v4.sqlite");
        using(var connection=new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command=connection.CreateCommand();
            var names=typeof(Database).Assembly.GetManifestResourceNames().Where(x=>x.Contains(".Migrations.")&&!x.Contains("005_")&&!x.Contains("006_")&&!x.Contains("007_")).Order().ToList();
            for(int i=0;i<names.Count;i++)
            {
                using var stream=typeof(Database).Assembly.GetManifestResourceStream(names[i])!;
                using var reader=new StreamReader(stream);
                command.CommandText=reader.ReadToEnd();command.ExecuteNonQuery();
                command.CommandText=$"INSERT INTO SchemaVersions(Version,CreatedUtc,UpdatedUtc) VALUES({i+1},'2026-01-01','2026-01-01')";
                command.ExecuteNonQuery();
            }
            command.CommandText="INSERT INTO Expenses(Category,Description,AmountMinor,CreatedUtc,UpdatedUtc) VALUES('Rent','Legacy rent',12345,'2026-01-01 18:00:00','2026-01-01 18:00:00')";
            command.ExecuteNonQuery();
        }
        Database.Initialize(path);
        using var db=Database.Open(path);var legacy=db.Expenses.Single();
        Assert.Equal(new DateTime(2026,1,1),legacy.ExpenseDate);Assert.Equal(12345,legacy.AmountMinor);Assert.False(legacy.Paid);
        Assert.Equal(Database.CurrentVersion,db.SchemaVersions.Max(x=>x.Version));
    }
    public void Dispose(){SqliteConnection.ClearAllPools();if(Directory.Exists(root))Directory.Delete(root,true);}
}
