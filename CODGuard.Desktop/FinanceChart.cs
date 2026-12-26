using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CODGuard.Application;

namespace CODGuard.Desktop;

public sealed class FinanceChart : FrameworkElement
{
    public static readonly DependencyProperty TrendProperty=DependencyProperty.Register(nameof(Trend),typeof(IReadOnlyList<FinanceTrend>),typeof(FinanceChart),
        new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LabelBrushProperty=DependencyProperty.Register(nameof(LabelBrush),typeof(Brush),typeof(FinanceChart),
        new FrameworkPropertyMetadata(Brushes.Gray,FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty GridBrushProperty=DependencyProperty.Register(nameof(GridBrush),typeof(Brush),typeof(FinanceChart),
        new FrameworkPropertyMetadata(Brushes.LightGray,FrameworkPropertyMetadataOptions.AffectsRender));
    public IReadOnlyList<FinanceTrend>? Trend {get=>(IReadOnlyList<FinanceTrend>?)GetValue(TrendProperty);set=>SetValue(TrendProperty,value);}
    public Brush LabelBrush {get=>(Brush)GetValue(LabelBrushProperty);set=>SetValue(LabelBrushProperty,value);}
    public Brush GridBrush {get=>(Brush)GetValue(GridBrushProperty);set=>SetValue(GridBrushProperty,value);}
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var points=Trend??[];
        var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Label(string text)=>new(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,LabelBrush,dpi);
        if(points.Count==0){dc.DrawText(Label("No dated revenue or costs in this period."),new Point(8,20));return;}
        if(ActualWidth<150||ActualHeight<70)return;
        var values=points.SelectMany(x=>new[]{x.RevenueMinor,x.GrossMinor,x.OperatingMinor}).Select(x=>(double)x/100).ToList();
        var min=Math.Min(0,values.Min());var max=Math.Max(0,values.Max());if(max==min)max=min+1;
        var left=Math.Max(60,Math.Max(Label(min.ToString("N0")).Width,Label(max.ToString("N0")).Width)+12);
        var right=ActualWidth-12;var top=12d;var bottom=ActualHeight-26d;if(right<=left)return;
        double Y(double value)=>bottom-(value-min)/(max-min)*(bottom-top);
        var totalDays=Math.Max(1,(points[^1].Date-points[0].Date).TotalDays);
        double X(FinanceTrend point)=>points.Count==1?(left+right)/2:left+(point.Date-points[0].Date).TotalDays/totalDays*(right-left);
        var gridPen=new Pen(GridBrush,1);
        for(int i=0;i<=4;i++)
        {
            var v=min+(max-min)*i/4;var y=Y(v);
            dc.DrawLine(gridPen,new Point(left,y),new Point(right,y));
            dc.DrawText(Label(v.ToString("N0")),new Point(2,y-7));
        }
        dc.DrawLine(new Pen(LabelBrush,1),new Point(left,Y(0)),new Point(right,Y(0)));
        dc.DrawText(Label(points[0].Date.ToString("dd MMM yy")),new Point(left,bottom+7));
        if(points.Count>1)
        {
            var end=Label(points[^1].Date.ToString("dd MMM yy"));
            dc.DrawText(end,new Point(right-end.Width,bottom+7));
        }
        void Series(Func<FinanceTrend,long> select,Brush brush)
        {
            var pen=new Pen(brush,2);Point? prior=null;
            foreach(var item in points)
            {
                var pos=new Point(X(item),Y((double)select(item)/100));
                if(prior.HasValue)dc.DrawLine(pen,prior.Value,pos);
                if(points.Count<=35)dc.DrawEllipse(brush,null,pos,2.5,2.5);
                prior=pos;
            }
        }
        Series(x=>x.RevenueMinor,new SolidColorBrush(Color.FromRgb(14,165,233)));
        Series(x=>x.GrossMinor,new SolidColorBrush(Color.FromRgb(20,184,166)));
        Series(x=>x.OperatingMinor,new SolidColorBrush(Color.FromRgb(217,119,6)));
    }
}
