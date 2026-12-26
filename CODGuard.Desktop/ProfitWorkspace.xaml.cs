using System.Windows;
using System.Windows.Controls;
namespace CODGuard.Desktop;
public partial class ProfitWorkspace : UserControl
{
    public ProfitWorkspace() { InitializeComponent(); }
    private void MetricClicked(object sender,RoutedEventArgs e)
    {
        if(sender is not Button{Tag:FinanceCard card}||DataContext is not ProfitPage page)return;
        page.SelectedCard=card;
        if(card.Metric=="COD")CodSection.BringIntoView();
        else if(card.Metric=="Returns")ReturnSection.BringIntoView();
        else DrillSection.BringIntoView();
    }
}
