using CODGuard.Core;
using System.Globalization;
using System.Windows.Data;

namespace CODGuard.Desktop;

public sealed class MinorConverter : IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture) => value is long minor ? Money.FromMinorUnits(minor).ToString("N2",culture) : "";
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture) => throw new NotSupportedException();
}

