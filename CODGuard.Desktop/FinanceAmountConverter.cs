using System.Globalization;
using System.Windows.Data;
using CODGuard.Core;

namespace CODGuard.Desktop;
public sealed class FinanceAmountConverter : IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture) =>
        value is long amount?Money.FromMinorUnits(amount).ToString("N2",culture):"Unavailable";
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>throw new NotSupportedException();
}
