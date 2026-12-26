using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CODGuard.Application;
using CODGuard.Infrastructure;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace CODGuard.Desktop;

public static class ReportDocuments
{
    public static FlowDocument Create(BusinessReport report, ReportBranding brand)
    {
        var document=new FlowDocument{FontFamily=new FontFamily("Nirmala UI, Global User Interface"),FontSize=11,PagePadding=new Thickness(31,125,31,35),
            ColumnWidth=double.PositiveInfinity,Language=XmlLanguage.GetLanguage("en-LK"),PageWidth=1122,PageHeight=793};
        var table=new Table{CellSpacing=0};
        foreach(var col in report.Columns)table.Columns.Add(new TableColumn{Width=new GridLength(col.Money ? 0.85 : 1,GridUnitType.Star)});
        var group=new TableRowGroup();table.RowGroups.Add(group);
        void Append(IEnumerable<string> values,bool emphasized=false)
        {
            var row=new TableRow();group.Rows.Add(row);
            if(emphasized){row.Background=Brushes.AliceBlue;row.FontWeight=FontWeights.Bold;}
            foreach(var value in values)
                row.Cells.Add(new TableCell(new Paragraph(new Run(value)){Margin=new Thickness(4,5,4,5)})
                    {BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(0,0,0,1)});
        }
        foreach(var row in report.Rows)
            Append(row.Select(v=>v switch
            {
                null=>"—",decimal money=>money.ToString(brand.MoneyFormat,CultureInfo.InvariantCulture),
                DateTime date=>date.ToString(report.Request.Kind==ReportKind.MonthlySales?"yyyy-MM":brand.DateFormat,CultureInfo.InvariantCulture),
                bool flag=>UiText.Get(flag?"Yes":"No"),ReportLabel label=>UiText.Get(label.Text),_=>Convert.ToString(v,CultureInfo.InvariantCulture)??""
            }));
        if(report.Rows.Count==0)document.Blocks.Add(new Paragraph(new Run(UiText.Get("No records match this report."))));
        Append(report.Columns.Select((c,i)=>i==0?UiText.Get("Totals"):
            report.Total(i) is decimal amount?amount.ToString(c.Money?brand.MoneyFormat:"0",CultureInfo.InvariantCulture):""),true);
        document.Blocks.Add(table);return document;
    }

    public static DocumentPaginator Pages(BusinessReport report, ReportBranding brand) => new ReportPaginator(Create(report,brand),brand,report);

    public static void SavePdf(string path,BusinessReport report,ReportBranding brand)
    {
        var pages=Pages(report,brand);pages.ComputePageCount();
        using var pdf=new PdfDocument();
        pdf.Info.Title=brand.Title;pdf.Info.Author=brand.Business;
        for(int i=0;i<pages.PageCount;i++)
        {
            using var source=pages.GetPage(i);
            var page=pdf.AddPage();page.Width=XUnit.FromPoint(source.Size.Width*0.75);page.Height=XUnit.FromPoint(source.Size.Height*0.75);
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(source.Size.Width*1.5),(int)Math.Ceiling(source.Size.Height*1.5),144,144,PixelFormats.Pbgra32);
            bitmap.Render(source.Visual);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream=new MemoryStream();encoder.Save(stream);stream.Position=0;
            using var image=XImage.FromStream(stream);
            using var graphics=XGraphics.FromPdfPage(page);
            graphics.DrawImage(image,0,0,page.Width.Point,page.Height.Point);
        }
        pdf.Save(path);
    }

    internal static BitmapSource Image(byte[] bytes)
    {
        using var stream=new MemoryStream(bytes);
        var image=new BitmapImage();
        image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=300;image.StreamSource=stream;
        image.EndInit();image.Freeze();return image;
    }

    private sealed class ReportPaginator : DocumentPaginator
    {
        private readonly DocumentPaginator inner;
        private readonly ReportBranding brand;
        private readonly FinancePeriod period;
        private readonly IReadOnlyList<ReportColumn> columns;
        private readonly BitmapSource? logo;
        public ReportPaginator(FlowDocument doc,ReportBranding brand,BusinessReport report)
        {
            inner=((IDocumentPaginatorSource)doc).DocumentPaginator;
            inner.PageSize=new Size(doc.PageWidth,doc.PageHeight);
            this.brand=brand;period=report.Request.Period;columns=report.Columns;
            logo=brand.Logo is {Length:>0}?Image(brand.Logo):null;
        }
        public override bool IsPageCountValid=>inner.IsPageCountValid;
        public override int PageCount=>inner.PageCount;
        public override Size PageSize{get=>inner.PageSize;set=>inner.PageSize=value;}
        public override IDocumentPaginatorSource Source=>inner.Source;
        public override void ComputePageCount()=>inner.ComputePageCount();
        public override DocumentPage GetPage(int pageNumber)
        {
            var content=inner.GetPage(pageNumber);
            if(content==DocumentPage.Missing)return content;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White,null,new Rect(content.Size));
                dc.DrawRectangle(new VisualBrush(content.Visual){Stretch=Stretch.Fill,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top,
                    ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(content.Size)},null,new Rect(content.Size));
                void Text(string value,double x,double y,double size,bool bold=false,double? width=null)
                {
                    var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Nirmala UI, Global User Interface"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),
                        size,Brushes.Black,1.5){MaxTextWidth=Math.Max(1,width??content.Size.Width-x-35),MaxLineCount=width.HasValue?2:1,Trimming=TextTrimming.CharacterEllipsis};
                    dc.DrawText(text,new Point(x,y));
                }
                if(logo is not null)
                {
                    var scale=Math.Min(78d/logo.Width,48d/logo.Height);
                    dc.DrawImage(logo,new Rect(31,22,logo.Width*scale,logo.Height*scale));
                }
                var left=logo is null?31:124;
                Text(brand.Business,left,17,19,true);
                Text(brand.Title,left,42,16,true);
                Text($"{period.From.ToString(brand.DateFormat)} – {period.To.ToString(brand.DateFormat)}  ·  LKR  ·  {UiText.Get("Generated")} {brand.Generated.ToString(brand.DateFormat)}",left,67,11);
                dc.DrawLine(new Pen(Brushes.Teal,1),new Point(31,91),new Point(content.Size.Width-31,91));
                dc.DrawRectangle(Brushes.AliceBlue,null,new Rect(31,99,content.Size.Width-62,26));
                var unit=(content.Size.Width-62)/columns.Sum(col=>col.Money?0.85:1);
                double x=31;
                foreach(var col in columns)
                {
                    var width=unit*(col.Money?0.85:1);
                    Text(UiText.Get(col.Label),x+4,101,10,true,width-8);x+=width;
                }
                Text($"{UiText.Get("Page")} {pageNumber+1} / {PageCount}",31,content.Size.Height-24,10);
            }
            return new DocumentPage(visual,content.Size,new Rect(content.Size),new Rect(content.Size));
        }
    }
}
