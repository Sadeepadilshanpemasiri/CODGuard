using System.Windows;

namespace CODGuard.Desktop;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel model)
    {
        InitializeComponent();
        DataContext = model;
    }
}
