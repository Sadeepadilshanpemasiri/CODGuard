using CODGuard.Application;
using CODGuard.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CODGuard.Desktop;

public static class Documents
{
    public static FlowDocument CreateInquiry(BusinessSettings? profile,IReadOnlyList<RecoveryRow> rows)
    {
        if(rows.Count==0)throw new ArgumentException("No payments require review in the current filter.");
        var doc=Document(profile,"Courier payment inquiry");
        Text(doc,$"Prepared {BusinessRules.BusinessDate:yyyy-MM-dd}. Payment requires verification. Please review the following tracking references and confirm the settlement details.");
        Table(doc,["Courier / tracking","Expected LKR","Reported LKR","Confirmed LKR","Balance LKR","Review"],
            rows.Select(r=>new[]{r.Courier+"\n"+r.Tracking+"\n"+r.OrderNumber,
                Money.FromMinorUnits(r.ExpectedMinor).ToString("N2"),Money.FromMinorUnits(r.ReportedMinor).ToString("N2"),
                Money.FromMinorUnits(r.ConfirmedMinor).ToString("N2"),Money.FromMinorUnits(r.OutstandingMinor).ToString("N2"),
                r.Discrepancies}));
        Text(doc,$"Total expected LKR {Money.FromMinorUnits(rows.Sum(x=>x.ExpectedMinor)):N2} · reported LKR {Money.FromMinorUnits(rows.Sum(x=>x.ReportedMinor)):N2} · bank-confirmed LKR {Money.FromMinorUnits(rows.Sum(x=>x.ConfirmedMinor)):N2} · outstanding LKR {Money.FromMinorUnits(rows.Sum(x=>x.OutstandingMinor)):N2}.");
        Text(doc,"Courier-reported remittance is recorded separately from user-confirmed bank receipt. Please provide transaction references and clarify any deductions.");
        return doc;
    }
    public static void PrintInquiry(BusinessSettings? profile,IReadOnlyList<RecoveryRow> rows)=>
        Print(CreateInquiry(profile,rows),"Courier payment inquiry",null);
    private static FlowDocument Document(BusinessSettings? profile,string title)
    {
        var doc = new FlowDocument { FontFamily=new FontFamily("Global User Interface"), FontSize=12, PagePadding=new Thickness(45), ColumnWidth=double.PositiveInfinity };
        doc.Blocks.Add(new Paragraph(new Run(profile?.Name??"CODGuard LK")) { FontSize=18,Foreground=Brushes.Teal,FontWeight=FontWeights.Bold });
        if(profile is not null) Text(doc, $"{profile.Phone}  {profile.Email}");
        doc.Blocks.Add(new Paragraph(new Run(UiText.Get(title))) { FontSize=24,FontWeight=FontWeights.SemiBold });
        return doc;
    }
    private static void Text(FlowDocument doc,string value) => doc.Blocks.Add(new Paragraph(new Run(value)) { Margin=new Thickness(0,3,0,6) });
    private static void Table(FlowDocument doc,string[] headers,IEnumerable<string[]> data)
    {
        var table=new Table { CellSpacing=0 };
        foreach(var _ in headers) table.Columns.Add(new TableColumn());
        var group=new TableRowGroup();table.RowGroups.Add(group);
        foreach(var values in new[]{headers}.Concat(data))
        {
            var row=new TableRow();group.Rows.Add(row);
            foreach(var value in values)
                row.Cells.Add(new TableCell(new Paragraph(new Run(value)) { Margin=new Thickness(4) }) { BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(0,0,0,1) });
        }
        group.Rows[0].Background=Brushes.LightGray;doc.Blocks.Add(table);
    }
    public static void PrintOrder(BusinessSettings? profile,OrderDetail d,string type,CommercialSettings? preferences=null)
        => Print(CreateOrder(profile,d,type,preferences),type,preferences);

    public static FlowDocument CreateOrder(BusinessSettings? profile,OrderDetail d,string type,CommercialSettings? preferences=null)
    {
        var doc=Document(profile,type);var o=d.Order;
        Text(doc,$"{o.OrderNumber}  ·  {o.OrderDate.ToString(preferences?.DateFormat??"yyyy-MM-dd")}  ·  {UiText.Get(o.Status)}");
        Text(doc,$"{o.CustomerName}  |  {o.CustomerPhone}\n{o.DeliveryAddress}, {o.City}, {o.District}");
        if(type=="Shipping label")
        {
            Text(doc,$"{UiText.Get("Tracking")}  {d.Shipments.LastOrDefault(s=>s.Status!="Cancelled")?.TrackingNumber??"—"}");
            Text(doc,$"COD  LKR {Money.FromMinorUnits(d.Totals.CodMinor):N2}");
            Text(doc,UiText.Get("Internal shipping label. Use the official waybill supplied by your courier."));
            return doc;
        }
        if(type=="Thermal receipt")
        {
            foreach(var line in d.Lines)
                Text(doc,$"{line.ProductName} × {line.Quantity}   {Money.FromMinorUnits(line.UnitPriceMinor*line.Quantity):N2}");
            Text(doc,$"{UiText.Get("Total")} LKR {Money.FromMinorUnits(d.Totals.TotalMinor):N2}\n{UiText.Get("Advance")} LKR {Money.FromMinorUnits(o.AdvanceMinor):N2}\nCOD LKR {Money.FromMinorUnits(d.Totals.CodMinor):N2}");
            return doc;
        }
        if(type=="Invoice")
        {
            Table(doc,["SKU","Item","Qty","Unit price","Amount"],d.Lines.Select(l=>new[]{l.Sku,l.ProductName+" "+l.Variant,l.Quantity.ToString(),
                Money.FromMinorUnits(l.UnitPriceMinor).ToString("N2"),Money.FromMinorUnits(checked(l.UnitPriceMinor*l.Quantity)).ToString("N2")}));
            Text(doc,$"Subtotal LKR {Money.FromMinorUnits(d.Totals.SubtotalMinor):N2}\nDiscount LKR {Money.FromMinorUnits(d.Totals.DiscountMinor):N2}\nDelivery LKR {Money.FromMinorUnits(d.Totals.DeliveryMinor):N2}\nTotal LKR {Money.FromMinorUnits(d.Totals.TotalMinor):N2}\nAdvance LKR {Money.FromMinorUnits(d.Totals.AdvanceMinor):N2}\nCOD LKR {Money.FromMinorUnits(d.Totals.CodMinor):N2}\nCredit LKR {Money.FromMinorUnits(d.Totals.CustomerBalanceMinor):N2}");
        }
        else Table(doc,["SKU","Item","Variant","Quantity"],d.Lines.Select(l=>new[]{l.Sku,l.ProductName,l.Variant,l.Quantity.ToString()}));
        Text(doc,"Internal business document · not an official courier waybill."); return doc;
    }
    public static void PrintManifest(BusinessSettings? profile,IEnumerable<OrderDetail> orders,IReadOnlyList<CourierCompany> couriers,CommercialSettings? preferences=null)
        => Print(CreateManifest(profile,orders,couriers),"Dispatch manifest",preferences);

    public static FlowDocument CreateManifest(BusinessSettings? profile,IEnumerable<OrderDetail> orders,IReadOnlyList<CourierCompany> couriers)
    {
        var doc=Document(profile,"Dispatch manifest");var details=orders.ToList();
        if(details.Count==0) throw new ArgumentException("No pending or dispatched orders on this page.");
        Text(doc,$"{BusinessRules.BusinessDate:yyyy-MM-dd} · {details.Count} orders");
        Table(doc,["Order","Courier","Customer / phone","Delivery address","Reference","COD (LKR)"],details.Select(d=>new[]{d.Order.OrderNumber,
            couriers.FirstOrDefault(c=>c.Id==d.Shipments.LastOrDefault()?.CourierCompanyId)?.Name??"",d.Order.CustomerName+"\n"+d.Order.CustomerPhone,
            $"{d.Order.DeliveryAddress}, {d.Order.City}, {d.Order.District}",d.Shipments.LastOrDefault()?.TrackingNumber??"",Money.FromMinorUnits(d.Totals.CodMinor).ToString("N2")}));
        Text(doc,"Internal dispatch manifest · not an official courier waybill."); return doc;
    }
    private static void Print(FlowDocument doc,string title,CommercialSettings? preferences)
    {
        if(preferences?.Logo is {Length:>0} logo)
            doc.Blocks.InsertBefore(doc.Blocks.FirstBlock,new BlockUIContainer(new Image{Source=ReportDocuments.Image(logo),Width=92,Height=30,HorizontalAlignment=HorizontalAlignment.Left,Stretch=Stretch.Uniform}));
        var millimetres=96d/25.4;
        if(title=="Thermal receipt")
        {
            doc.PageWidth=(preferences?.ReceiptWidth??80)*millimetres;doc.PageHeight=180*millimetres;
            doc.PagePadding=new Thickness(8);doc.FontSize=10;
        }
        else if(title=="Shipping label")
        {
            doc.PageWidth=384;doc.PageHeight=576;doc.PagePadding=new Thickness(20);
        }
        else {doc.PageWidth=210*millimetres;doc.PageHeight=297*millimetres;}
        var pages=((IDocumentPaginatorSource)doc).DocumentPaginator;
        pages.PageSize=new Size(doc.PageWidth,doc.PageHeight);
        PrintPreview.Open(pages,UiText.Get(title),new System.Printing.PageMediaSize(doc.PageWidth,doc.PageHeight));
    }
}

