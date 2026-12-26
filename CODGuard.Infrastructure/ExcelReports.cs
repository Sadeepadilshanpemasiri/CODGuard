using ClosedXML.Excel;
using CODGuard.Application;
using CODGuard.Core;

namespace CODGuard.Infrastructure;

public sealed record ReportBranding(string Business,string Title,DateTime Generated,string DateFormat,string MoneyFormat,byte[]? Logo);
public static class ExcelReports
{
    public static void Save(string path,BusinessReport report,ReportBranding branding,Func<string,string>? label=null)
    {
        label??=s=>s;
        using var workbook=new XLWorkbook();
        var sheet=workbook.AddWorksheet("CODGuard");
        sheet.PageSetup.PageOrientation=XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1,0);
        sheet.PageSetup.SetRowsToRepeatAtTop(1,5);
        sheet.PageSetup.Footer.Right.AddText(XLHFPredefinedText.PageNumber);
        sheet.Cell(1,1).Value=Spreadsheets.SafeText(branding.Business);
        sheet.Cell(2,1).Value=branding.Title;
        sheet.Cell(3,1).Value=$"{label("Generated")} {branding.Generated.ToString(branding.DateFormat)} · {Money.Currency}";
        sheet.Cell(4,1).Value=$"{report.Request.Period.From.ToString(branding.DateFormat)} – {report.Request.Period.To.ToString(branding.DateFormat)}";
        if(branding.Logo is {Length:>0} logo)
        {
            using var stream=new MemoryStream(logo);
            var picture=sheet.AddPicture(stream).MoveTo(sheet.Cell(1,Math.Max(2,report.Columns.Count)));
            picture.Height=44;
            picture.Width=Math.Clamp(picture.Width,32,145);
        }
        for(int i=0;i<report.Columns.Count;i++)sheet.Cell(5,i+1).Value=label(report.Columns[i].Label);
        int row=6;
        foreach(var values in report.Rows)
        {
            for(int i=0;i<values.Length;i++)
            {
                var cell=sheet.Cell(row,i+1);
                switch(values[i])
                {
                    case decimal money:cell.Value=(double)money;cell.Style.NumberFormat.Format=branding.MoneyFormat=="F2"?"0.00":"#,##0.00";break;
                    case int count:cell.Value=count;break;
                    case DateTime date:cell.Value=report.Request.Kind==ReportKind.MonthlySales?date.ToString("yyyy-MM"):date.ToString(branding.DateFormat);break;
                    case bool flag:cell.Value=label(flag?"Yes":"No");break;
                    case ReportLabel text:cell.Value=Spreadsheets.SafeText(label(text.Text));break;
                    case string text:cell.Value=Spreadsheets.SafeText(text);break;
                }
            }
            row++;
        }
        sheet.Cell(row,1).Value=label("Totals");
        for(int i=0;i<report.Columns.Count;i++)
            if(report.Total(i) is decimal total)
            {
                sheet.Cell(row,i+1).Value=(double)total;
                if(report.Columns[i].Money)sheet.Cell(row,i+1).Style.NumberFormat.Format=branding.MoneyFormat=="F2"?"0.00":"#,##0.00";
            }
        sheet.Row(1).Style.Font.FontSize=17;
        sheet.Row(5).Style.Font.Bold=true;sheet.Row(row).Style.Font.Bold=true;
        sheet.Range(5,1,5,report.Columns.Count).Style.Fill.BackgroundColor=XLColor.FromHtml("#DDEFEF");
        sheet.SheetView.FreezeRows(5);
        for(int i=1;i<=report.Columns.Count;i++)sheet.Column(i).Width=report.Columns[i-1].Money?15:22;
        workbook.SaveAs(path);
    }
}
