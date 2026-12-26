using System.Windows;
using System.Windows.Controls;
namespace CODGuard.Desktop;
public partial class RecoveryWorkspace : UserControl
{
    public RecoveryWorkspace() { InitializeComponent(); }
    private void BringSectionIntoView(object sender,RoutedEventArgs e)
    {
        if(sender is Button{Tag:FrameworkElement target})target.BringIntoView();
    }
}
