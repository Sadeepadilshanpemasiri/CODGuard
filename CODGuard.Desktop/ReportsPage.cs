using System.Collections.ObjectModel;
using System.Data;
using System.Printing;
using System.Windows.Input;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Win32;

namespace CODGuard.Desktop;

public sealed record ReportOption(ReportKind Kind,string Title);
public sealed class ReportsPage : FinancePeriodPage
{
    private ReportOption selected;
    private Customer? customer;
    private CourierCompany? courier;
    private DataView? preview;
    private string totals="";
    public static readonly ReportOption[] Options =
    [
        new(ReportKind.OrderSummary,"Order summary"),new(ReportKind.DailySales,"Daily sales"),new(ReportKind.MonthlySales,"Monthly sales"),
        new(ReportKind.CourierSettlement,"Courier settlement statement"),new(ReportKind.OutstandingCod,"Outstanding COD payments"),
        new(ReportKind.OverdueSettlements,"Overdue settlements"),new(ReportKind.ReconciliationDiscrepancies,"Reconciliation discrepancies"),
        new(ReportKind.CourierInquiry,"Courier payment inquiry"),new(ReportKind.ReturnLosses,"Return losses"),new(ReportKind.ProductProfitability,"Product profitability"),
        new(ReportKind.InventoryMovements,"Inventory movements"),new(ReportKind.Expenses,"Expense report"),new(ReportKind.OperatingProfit,"Operating profit"),
        new(ReportKind.CustomerHistory,"Customer order history")
    ];
    public ReportsPage(BusinessOperations service,Action changed,ILocalLog log):base(service,changed,log)
    {
        Types=Options.Select(r=>r with {Title=UiText.Get(r.Title)}).ToList();selected=Types[0];
        Customers=Service.Customers();Couriers=[new CourierCompany{Name=UiText.Get("All couriers")},..Service.Couriers()];Courier=Couriers[0];
        ExcelCommand=ActionCommand(()=>Export(true));
        PdfCommand=ActionCommand(()=>Export(false));
        PrintCommand=ActionCommand(()=>
        {
            var report=Build();var brand=Brand();
            var pages=ReportDocuments.Pages(report,brand);
            PrintPreview.Open(pages,brand.Title,new PageMediaSize(pages.PageSize.Width,pages.PageSize.Height));
        });
        Refresh();
    }
    public IReadOnlyList<ReportOption> Types{get;}
    public IReadOnlyList<Customer> Customers{get;}
    public IReadOnlyList<CourierCompany> Couriers{get;}
    public ReportOption Selected{get=>selected;set{if(value is null)return;Set(ref selected,value);Raise(nameof(ShowCustomer));Raise(nameof(ShowCourier));}}
    public Customer? Customer{get=>customer;set=>Set(ref customer,value);}
    public CourierCompany? Courier{get=>courier;set=>Set(ref courier,value);}
    public bool ShowCustomer=>Selected.Kind==ReportKind.CustomerHistory;
    public bool ShowCourier=>Selected.Kind is ReportKind.CourierSettlement or ReportKind.OutstandingCod or ReportKind.OverdueSettlements or ReportKind.CourierInquiry or ReportKind.ReconciliationDiscrepancies;
    public DataView? Preview{get=>preview;private set=>Set(ref preview,value);}
    public string Totals{get=>totals;private set=>Set(ref totals,value);}
    public ICommand ExcelCommand{get;}
    public ICommand PdfCommand{get;}
    public ICommand PrintCommand{get;}
    private BusinessReport Build()=>Service.Report(new(Selected.Kind,Period(),ShowCourier&&Courier?.Id>0?Courier.Id:null,ShowCustomer?Customer?.Id:null));
    private ReportBranding Brand()
    {
        var options=Service.CommercialPreferences();
        return new(Service.Profile()?.Name??"CODGuard LK",Selected.Title,BusinessRules.BusinessDate,options.DateFormat,options.CurrencyFormat,options.IncludeReportLogo?options.Logo:null);
    }
    protected override void Refresh()
    {
        var report=Build();var brand=Brand();
        var table=new DataTable();
        foreach(var col in report.Columns)table.Columns.Add(UiText.Get(col.Label));
        foreach(var values in report.Rows.Take(500))
            table.Rows.Add(values.Select(v=>(object)(v switch{null=>"—",DateTime d=>d.ToString(report.Request.Kind==ReportKind.MonthlySales?"yyyy-MM":brand.DateFormat),
                decimal n=>n.ToString(brand.MoneyFormat),ReportLabel text=>UiText.Get(text.Text),bool flag=>UiText.Get(flag?"Yes":"No"),_=>v.ToString()??""})).ToArray());
        Preview=table.DefaultView;
        var amounts=report.Columns.Select((c,i)=>(c,n:report.Total(i))).Where(x=>x.n.HasValue)
            .Select(x=>UiText.Get(x.c.Label)+" "+x.n!.Value.ToString(x.c.Money?brand.MoneyFormat:"0"));
        Totals=$"{report.Rows.Count} {UiText.Get("records")} · LKR · "+string.Join("  |  ",amounts);
        if(report.Rows.Count>500)Totals+="\n"+UiText.Get("Preview shows the first 500 rows. Exports include all rows.");
    }
    private void Export(bool workbook)
    {
        var report=Build();var brand=Brand();
        var filter=workbook?"Excel (*.xlsx)|*.xlsx":"PDF (*.pdf)|*.pdf";
        var dialog=new SaveFileDialog{Filter=filter,FileName=Selected.Kind+(workbook?".xlsx":".pdf")};
        if(dialog.ShowDialog()!=true)return;
        if(workbook)ExcelReports.Save(dialog.FileName,report,brand,UiText.Get);
        else ReportDocuments.SavePdf(dialog.FileName,report,brand);
        Message=UiText.Get("Report saved.");
    }
}
