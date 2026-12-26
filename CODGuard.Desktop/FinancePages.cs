using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Win32;

namespace CODGuard.Desktop;

public abstract class FinancePeriodPage : OperationPage
{
    private DateTime? from=new DateTime(BusinessRules.BusinessDate.Year,BusinessRules.BusinessDate.Month,1);
    private DateTime? to=BusinessRules.BusinessDate;
    protected FinancePeriodPage(BusinessOperations service,Action changed,ILocalLog log):base(service,changed,log)
    {
        PeriodCommand=new Command(value=>Run(()=>
        {
            var today=BusinessRules.BusinessDate;
            From=(string?)value switch
            {
                "Day"=>today,"Week"=>today.AddDays(-((int)today.DayOfWeek+6)%7),
                "Year"=>new DateTime(today.Year,1,1),_=>new DateTime(today.Year,today.Month,1)
            };
            To=today;Refresh();
        }));
        SearchCommand=ActionCommand(Refresh);
    }
    public DateTime? From{get=>from;set=>Set(ref from,value);}
    public DateTime? To{get=>to;set=>Set(ref to,value);}
    public ICommand PeriodCommand{get;}
    public ICommand SearchCommand{get;}
    protected FinancePeriod Period()=>new(From??throw new ArgumentException("Choose a start date."),To??throw new ArgumentException("Choose an end date."));
    protected abstract void Refresh();
    protected static long Minor(string value)=>Money.ToMinorUnits(DecimalValue(value));
    protected static string Display(long minor)=>Money.FromMinorUnits(minor).ToString("N2",CultureInfo.InvariantCulture);
}

public sealed class ExpensePage : FinancePeriodPage
{
    private IReadOnlyList<ExpenseRow> rows=[];
    private IReadOnlyList<FinanceRevision> history=[];
    private ExpenseRow? selected;
    private FinanceOrderChoice? order;
    private ShipmentChoice? shipment;
    private DateTime? expenseDate=BusinessRules.BusinessDate;
    private DateTime? paidDate;
    private string category=FinanceRules.Categories[0],attachmentName="",auditReason="Expense recorded";
    private byte[]? attachment;
    private bool paid,covers;
    public ExpensePage(BusinessOperations service,Action changed,ILocalLog log):base(service,changed,log)
    {
        Orders=[new(0,"No linked order","",""),..Service.FinanceOrders()];
        Shipments=[new(0,0,"No linked shipment","","",0),..Service.ShipmentChoices()];
        NewCommand=ActionCommand(()=>{Selected=null;Fill(null);});
        SaveCommand=ActionCommand(()=>
        {
            var id=Service.SaveExpense(new(Selected?.Id??0,ExpenseDate??throw new ArgumentException("Choose expense date."),Category,Value("Notes"),
                Minor(Value("Amount")),Value("Reference"),Order?.Id>0?Order.Id:null,Shipment?.Id>0?Shipment.Id:null,Paid,Covers,AttachmentName,attachment,AuditReason,PaidDate));
            Refresh();Selected=Rows.FirstOrDefault(x=>x.Id==id);Changed();Message="Expense saved.";
        });
        ReverseCommand=ActionCommand(()=>
        {
            Service.ReverseExpense(Selected?.Id??throw new ArgumentException("Select an expense."),AuditReason);
            Refresh();Changed();Message="Expense reversed.";
        });
        AttachCommand=ActionCommand(()=>
        {
            var picker=new OpenFileDialog{Title="Attach expense evidence",Filter="Documents and images|*.pdf;*.png;*.jpg;*.jpeg;*.txt;*.xlsx;*.csv|All files|*.*"};
            if(picker.ShowDialog()!=true)return;
            if(new FileInfo(picker.FileName).Length>10*1024*1024)throw new ArgumentException("Attachment must be at most 10 MB.");
            attachment=File.ReadAllBytes(picker.FileName);AttachmentName=Path.GetFileName(picker.FileName);
        });
        RemoveAttachmentCommand=ActionCommand(()=>{attachment=null;AttachmentName="";});
        SaveAttachmentCommand=ActionCommand(()=>
        {
            if(attachment is null)throw new ArgumentException("No attachment selected.");
            var picker=new SaveFileDialog{FileName=AttachmentName,Filter="All files|*.*"};
            if(picker.ShowDialog()==true){File.WriteAllBytes(picker.FileName,attachment);Message="Attachment saved.";}
        });
        Fill(null);Refresh();
    }
    public string[] Categories=>FinanceRules.Categories;
    public IReadOnlyList<FinanceOrderChoice> Orders{get;}
    public IReadOnlyList<ShipmentChoice> Shipments{get;}
    public IReadOnlyList<ExpenseRow> Rows{get=>rows;private set=>Set(ref rows,value);}
    public IReadOnlyList<FinanceRevision> History{get=>history;private set=>Set(ref history,value);}
    public ExpenseRow? Selected{get=>selected;set{if(selected==value)return;Set(ref selected,value);Run(()=>Fill(value));}}
    public FinanceOrderChoice? Order{get=>order;set=>Set(ref order,value);}
    public ShipmentChoice? Shipment{get=>shipment;set=>Set(ref shipment,value);}
    public DateTime? ExpenseDate{get=>expenseDate;set=>Set(ref expenseDate,value);}
    public DateTime? PaidDate{get=>paidDate;set=>Set(ref paidDate,value);}
    public string Category{get=>category;set=>Set(ref category,value);}
    public string AttachmentName{get=>attachmentName;private set=>Set(ref attachmentName,value);}
    public string AuditReason{get=>auditReason;set=>Set(ref auditReason,value);}
    public bool Paid{get=>paid;set=>Set(ref paid,value);}
    public bool Covers{get=>covers;set=>Set(ref covers,value);}
    public ICommand NewCommand{get;} public ICommand SaveCommand{get;} public ICommand ReverseCommand{get;}
    public ICommand AttachCommand{get;} public ICommand RemoveAttachmentCommand{get;} public ICommand SaveAttachmentCommand{get;}
    protected override void Refresh()
    {
        var id=Selected?.Id;Rows=Service.ExpenseRows(Period());Selected=Rows.FirstOrDefault(x=>x.Id==id);
        Raise(nameof(TotalText));
    }
    public string TotalText=>$"LKR {Display(Rows.Where(x=>!x.Voided).Sum(x=>x.AmountMinor))} recorded expenses and payments in this period";
    private void Fill(ExpenseRow? e)
    {
        ExpenseDate=e?.Date??BusinessRules.BusinessDate;Category=e?.Category??Categories[0];Order=Orders.FirstOrDefault(x=>x.Id==(e?.OrderId??0));Shipment=Shipments.FirstOrDefault(x=>x.Id==(e?.ShipmentId??0));
        Paid=e?.Paid??false;PaidDate=e?.PaidDate;Covers=e?.CoversRecordedCost??false;AuditReason=e is null?"Expense recorded":"";
        Form(("Notes","Expense notes",e?.Notes??""),("Amount","Amount (LKR)",Amount(e?.AmountMinor??0)),("Reference","Unique receipt / invoice reference",e?.Reference??""));
        var data=e is null?("",(byte[]?)null):Service.ExpenseAttachment(e.Id);
        AttachmentName=data.Item1;attachment=data.Item2;History=e is null?[]:Service.FinanceHistory("Expense",e.Id);
    }
}

public sealed class InspectionEditor(ReturnInspectionRow row) : Observable
{
    private string sellable=row.Sellable.ToString(),damaged=row.Damaged.ToString(),lost=row.Lost.ToString(),pending=row.Pending.ToString(),unsellable=row.Unsellable.ToString();
    public long ProductId=>row.ProductId;
    public string Product=>row.Product;
    public int Quantity=>row.Quantity;
    public long UnitCostMinor=>row.UnitCostMinor;
    public string Sellable{get=>sellable;set=>Set(ref sellable,value);}
    public string Damaged{get=>damaged;set=>Set(ref damaged,value);}
    public string Lost{get=>lost;set=>Set(ref lost,value);}
    public string Pending{get=>pending;set=>Set(ref pending,value);}
    public string Unsellable{get=>unsellable;set=>Set(ref unsellable,value);}
}

public sealed class ReturnsPage : OperationPage
{
    private IReadOnlyList<ShipmentChoice> shipments=[];
    private IReadOnlyList<FinanceRevision> history=[];
    private IReadOnlyList<InspectionEditor> lines=[];
    private ShipmentChoice? selected;
    private DateTime? returnDate;
    private DateTime? refundDate;
    private string summary="Select a returning or returned shipment.";
    private ReturnDetail? detail;
    public ReturnsPage(BusinessOperations service,Action changed,ILocalLog log):base(service,changed,log)
    {
        SearchCommand=ActionCommand(Refresh);
        CalculateCommand=ActionCommand(Calculate);
        SaveCommand=ActionCommand(()=>
        {
            var id=Selected?.Id??throw new ArgumentException("Select a shipment.");
            var checks=Lines.Select(x=>new ReturnInspectionInput(x.ProductId,IntValue(x.Sellable),IntValue(x.Damaged),IntValue(x.Lost),IntValue(x.Pending),IntValue(x.Unsellable))).ToList();
            Service.SaveReturn(new(id,ReturnDate??throw new ArgumentException("Enter return date."),Value("Reason"),Value("Tracking"),
                Parse("Forward"),Parse("Return"),Parse("Packaging"),Parse("Refund"),Parse("Repair"),Value("Assessment"),Value("Dispute"),checks,Value("Audit"),RefundDate));
            Refresh();Changed();Message="Return details and inspected inventory saved.";
        });Refresh();
    }
    public IReadOnlyList<ShipmentChoice> Shipments{get=>shipments;private set=>Set(ref shipments,value);}
    public IReadOnlyList<FinanceRevision> History{get=>history;private set=>Set(ref history,value);}
    public IReadOnlyList<InspectionEditor> Lines{get=>lines;private set=>Set(ref lines,value);}
    public ShipmentChoice? Selected{get=>selected;set{if(selected==value)return;Set(ref selected,value);Run(Fill);}}
    public DateTime? ReturnDate{get=>returnDate;set=>Set(ref returnDate,value);}
    public DateTime? RefundDate{get=>refundDate;set=>Set(ref refundDate,value);}
    public string Summary{get=>summary;private set=>Set(ref summary,value);}
    public ICommand SearchCommand{get;} public ICommand SaveCommand{get;} public ICommand CalculateCommand{get;}
    private long Parse(string key)=>Money.ToMinorUnits(DecimalValue(Value(key)));
    private void Refresh()
    {
        var id=Selected?.Id;Shipments=Service.ReturnChoices();Selected=Shipments.FirstOrDefault(x=>x.Id==id);Fill();
    }
    private void Fill()
    {
        var r=Selected is null?null:Service.ReturnDetails(Selected.Id);
        detail=r;
        ReturnDate=r?.Date??BusinessRules.BusinessDate;
        RefundDate=r?.RefundDate;
        Form(("Reason","Return reason",r?.Reason??""),("Tracking","Return tracking",r?.ReturnTracking??""),("Forward","Forward courier (LKR)",Amount(r?.ForwardMinor??0)),
            ("Return","Return courier (LKR)",Amount(r?.ReturnMinor??0)),("Packaging","Packaging loss (LKR)",Amount(r?.PackagingMinor??0)),
            ("Refund","Actual refund paid (LKR)",Amount(r?.RefundMinor??0)),("Repair","Repair / reconditioning (LKR)",Amount(r?.RepairMinor??0)),
            ("Assessment","Inspection / damage assessment",r?.Assessment??""),("Dispute","Dispute notes",r?.DisputeNotes??""),("Audit","Audit reason",""));
        Lines=r?.Inspections.Select(x=>new InspectionEditor(x)).ToList()??[];
        History=r is null?[]:Service.FinanceHistory("Return",r.ShipmentId);
        Summary=r is null?"Select a returning or returned shipment.":$"Direct incurred expenses LKR {Amount(r.DirectCashCostsMinor)} · Inventory write-offs LKR {Amount(r.WrittenOffMinor)} · Recoverable inventory LKR {Amount(r.RecoveredMinor)} · Pending inventory cost LKR {Amount(r.PendingMinor)}\nReturn loss LKR {Amount(r.LossMinor)} · Refund paid LKR {Amount(r.RefundMinor)} · Potential lost sales {(r.PotentialSaleMinor.HasValue?Amount(r.PotentialSaleMinor.Value):"Unavailable")}.";
    }
    private void Calculate()
    {
        var saved=detail??throw new ArgumentException("Select a shipment.");
        long writtenOff=0,recovered=0,pending=0;
        foreach(var line in Lines)
        {
            var quantities=new[]{IntValue(line.Sellable),IntValue(line.Damaged),IntValue(line.Lost),IntValue(line.Pending),IntValue(line.Unsellable)};
            if(quantities.Any(x=>x<0)||quantities.Sum(x=>(long)x)!=line.Quantity)throw new ArgumentException("Disposition quantities must equal shipped quantity.");
            recovered+=quantities[0]*line.UnitCostMinor;pending+=(quantities[1]+quantities[3])*line.UnitCostMinor;
            writtenOff+=(quantities[2]+quantities[4])*line.UnitCostMinor;
        }
        var amounts=new[]{Parse("Forward"),Parse("Return"),Parse("Packaging"),Parse("Repair"),Parse("Refund")};
        if(amounts.Any(x=>x<0))throw new ArgumentException("Return amounts must be nonnegative.");
        var direct=FinanceRules.ReturnLoss(checked(amounts[0]+saved.CodFeeMinor),amounts[1],amounts[2],amounts[3],0);
        Summary=$"Preview · Direct incurred expenses LKR {Amount(direct)} · Inventory write-offs LKR {Amount(writtenOff)} · Recoverable LKR {Amount(recovered)} · Pending LKR {Amount(pending)}\nReturn loss LKR {Amount(checked(direct+writtenOff))} · Refund paid LKR {Amount(amounts[4])} · Potential lost sales {(saved.PotentialSaleMinor.HasValue?Amount(saved.PotentialSaleMinor.Value):"Unavailable")}.";
    }
}
public sealed record FinanceCard(string Label,string Value,string Metric);
public sealed record FinanceBar(string Label,long AmountMinor,double Percentage);
public sealed class ProfitPage : FinancePeriodPage
{
    private FinanceReport? report;
    private IReadOnlyList<FinanceCard> cards=[];
    private IReadOnlyList<FinanceBar> aging=[],returnCosts=[];
    private IReadOnlyList<FinanceTransaction> transactions=[];
    private FinanceCard? selectedCard;
    private string drillTitle="All underlying transactions";
    public ProfitPage(BusinessOperations service,Action changed,ILocalLog log):base(service,changed,log)
    {
        AllTransactionsCommand=ActionCommand(()=>{SelectedCard=null;Drill();});Refresh();
    }
    public FinanceReport? Report{get=>report;private set=>Set(ref report,value);}
    public IReadOnlyList<FinanceCard> Cards{get=>cards;private set=>Set(ref cards,value);}
    public IReadOnlyList<FinanceCard> PrimaryCards=>Cards.Take(6).ToList();
    public IReadOnlyList<FinanceCard> SecondaryCards=>Cards.Skip(6).ToList();
    public IReadOnlyList<FinanceBar> Aging{get=>aging;private set=>Set(ref aging,value);}
    public IReadOnlyList<FinanceBar> ReturnCosts{get=>returnCosts;private set=>Set(ref returnCosts,value);}
    public IReadOnlyList<FinanceTransaction> Transactions{get=>transactions;private set=>Set(ref transactions,value);}
    public FinanceCard? SelectedCard{get=>selectedCard;set{if(selectedCard==value)return;Set(ref selectedCard,value);Drill();}}
    public string DrillTitle{get=>drillTitle;private set=>Set(ref drillTitle,value);}
    public ICommand AllTransactionsCommand{get;}
    public string EmptyText=>Report?.Transactions.Count>0?"":"No dated business transactions for this period. Add and complete orders or record expenses.";
    public string AlertText=>Report?.Insights.Count>0?"":"No rule-based alerts for the selected period.";
    public string Definitions=>"Net sales = completed sales − sales refunds. Gross profit = net sales − historical COGS. Operating profit = gross profit − delivered courier costs − return loss − additional recorded expenses. Return loss = forward + return courier + incurred COD fee + packaging + repair + inventory write-offs. Recorded cash = advances + confirmed bank receipts − paid expenses and refunds on their payment dates; withheld fees are already netted from bank receipts. COD outstanding and aging are current balances for the selected delivery cohort. Courier rates use dispatched cohort; averages use dated outcomes only. Product contribution includes linked costs, excluding unallocated overhead. Linked advertising ratio uses recorded linked completed revenue and spend. Missing historical dates and quality records are flagged.";
    protected override void Refresh()
    {
        Report=Service.Finance(Period());var s=Report.Summary;
        FinanceCard Card(string label,long value,string metric)=>new(UiText.Get(label),Display(value),metric);
        Cards=[Card("Net sales revenue",s.NetSalesMinor,"Revenue"),Card("Gross profit",s.GrossMinor,"Gross"),Card("Operating profit",s.OperatingMinor,"Operating"),
            Card("Cash received",s.CashInMinor,"CashIn"),Card("Outstanding COD",s.OutstandingMinor,"COD"),Card("Return loss",s.ReturnLossMinor,"Returns"),
            Card("Order value",s.OrderValueMinor,"Orders"),Card("Completed sales",s.CompletedSalesMinor,"Sales"),Card("Recorded cash movement",s.RecordedCashMovementMinor,"Cash"),
            Card("Historical COGS",s.CogsMinor,"Gross"),Card("Delivered courier costs",s.CourierMinor,"Courier"),Card("Advertising expenses",s.AdvertisingMinor,"Advertising"),
            Card("Additional operating expenses",s.OperatingExpensesMinor,"Expenses"),Card("Refunds paid",s.RefundsMinor,"Refunds"),Card("Recorded cash outflows",s.CashOutMinor,"Cash"),
            Card("Customer delivery revenue",s.DeliveryRevenueMinor,"Sales"),Card("Sales discounts",s.DiscountsMinor,"Sales"),
            Card("Inventory write-offs",s.WriteOffMinor,"Returns"),Card("Recoverable inventory",s.RecoveredMinor,"Returns"),Card("Pending inventory cost",s.PendingInventoryMinor,"Returns"),
            new("Average completed order (LKR)",s.AverageOrderMinor is decimal avg?(avg/100).ToString("N2"):"Unavailable","Sales"),
            new("Return rate · dispatch cohort",s.ReturnRate is decimal rate?rate.ToString("P1"):"Unavailable","Returns")];
        Raise(nameof(PrimaryCards));Raise(nameof(SecondaryCards));
        static IReadOnlyList<FinanceBar> Bars(params (string Label,long Amount)[] values)
        {
            var max=values.Max(v=>v.Amount);
            return values.Select(v=>new FinanceBar(UiText.Get(v.Label),v.Amount,max>0?(double)v.Amount/max*100:0)).ToList();
        }
        var t=Report.Recovery.Totals;
        Aging=Bars(("1–7 days",t.Aging1Minor),("8–14 days",t.Aging2Minor),("15–30 days",t.Aging3Minor),("Over 30 days",t.Aging4Minor));
        ReturnCosts=Bars(("Forward courier",s.ReturnForwardMinor),("Return courier",s.ReturnFeeMinor),("COD fee after delivery",s.ReturnCodFeeMinor),("Packaging",s.PackagingMinor),("Repair",s.RepairMinor),("Inventory write-off",s.WriteOffMinor));
        SelectedCard=null;Drill();Raise(nameof(EmptyText));Raise(nameof(AlertText));
    }
    private void Drill()
    {
        var all=Report?.Transactions??[];var metric=SelectedCard?.Metric;
        DrillTitle=SelectedCard is null?"All underlying transactions":$"{SelectedCard.Label} · contributing transactions";
        Transactions=all.Where(t=>metric switch
        {
            "Orders"=>t.Kind=="Order value","Sales"=>t.Kind=="Completed sale","Revenue"=>t.RevenueMinor!=0,"Gross"=>t.RevenueMinor!=0||t.CostMinor!=0,
            "Operating"=>t.RevenueMinor!=0||t.CostMinor!=0||t.CourierMinor!=0||t.ReturnLossMinor!=0||t.ExpenseMinor!=0,
            "CashIn"=>t.CashInMinor!=0,"Cash"=>t.CashInMinor!=0||t.CashOutMinor!=0,"Returns"=>t.Kind=="Return loss",
            "Courier"=>t.CourierMinor!=0,"Advertising"=>FinanceRules.Advertising(t.Kind),"Expenses"=>t.ExpenseMinor!=0,
            "Refunds"=>t.Kind is "Customer refund" or "Return refund","COD"=>false,_=>true
        }).ToList();
        if(metric=="COD")DrillTitle="Outstanding COD · see shipment balances below";
    }
}
