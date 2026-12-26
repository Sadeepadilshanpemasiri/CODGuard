using System.Windows;
using System.Windows.Controls;
namespace CODGuard.Desktop;
public partial class OperationHost : UserControl
{
    public OperationHost() { InitializeComponent(); }
    private void BringTargetIntoView(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FrameworkElement target }) target.BringIntoView();
    }
}
