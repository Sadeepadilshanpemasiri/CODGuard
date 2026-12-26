using System.Windows.Controls;

namespace CODGuard.Desktop;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += (_, args) => Operations.Columns = args.NewSize.Width < 605 ? 2 : 4;
    }
}
