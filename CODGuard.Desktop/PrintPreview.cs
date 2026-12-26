using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CODGuard.Desktop;

internal static class PrintPreview
{
    public static void Open(DocumentPaginator pages,string name,PageMediaSize media)
    {
        pages.ComputePageCount();
        var fixedDocument=new FixedDocument();
        fixedDocument.DocumentPaginator.PageSize=pages.PageSize;
        for(int i=0;i<pages.PageCount;i++)
        {
            var source=pages.GetPage(i);
            var fixedPage=new FixedPage{Width=source.Size.Width,Height=source.Size.Height};
            var drawing=new System.Windows.Shapes.Rectangle
            {
                Width=source.Size.Width,Height=source.Size.Height,
                Fill=new System.Windows.Media.VisualBrush(source.Visual){Stretch=System.Windows.Media.Stretch.Fill}
            };
            fixedPage.Children.Add(drawing);
            var page=new PageContent{Child=fixedPage};fixedDocument.Pages.Add(page);
        }
        var viewer=new DocumentViewer{Document=fixedDocument};
        viewer.CommandBindings.Add(new System.Windows.Input.CommandBinding(System.Windows.Input.ApplicationCommands.Print,(_,_)=>Print()));
        var print=new Button{Content=UiText.Get("Choose printer and print"),Margin=new Thickness(12),HorizontalAlignment=HorizontalAlignment.Left};
        print.Click+=(_,_)=>Print();
        var panel=new DockPanel();DockPanel.SetDock(print,Dock.Top);panel.Children.Add(print);panel.Children.Add(viewer);
        var window=new Window{Title=name,Owner=System.Windows.Application.Current.MainWindow,Width=980,Height=740,Content=panel,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        window.ShowDialog();
        void Print()
        {
            var dialog=new PrintDialog();
            if(dialog.ShowDialog()!=true)return;
            var requested=dialog.PrintTicket.Clone();requested.PageMediaSize=media;
            var accepted=dialog.PrintQueue.MergeAndValidatePrintTicket(dialog.PrintTicket,requested).ValidatedPrintTicket;
            var size=accepted.PageMediaSize;
            if(size?.Width is double width&&size.Height is double height&&
               (Math.Abs(width-pages.PageSize.Width)>5||Math.Abs(height-pages.PageSize.Height)>5)&&
               (Math.Abs(height-pages.PageSize.Width)>5||Math.Abs(width-pages.PageSize.Height)>5))
            {
                if(MessageBox.Show(UiText.Get("The printer selected a different paper size. Print with these driver settings?"),name,
                    MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            }
            dialog.PrintTicket=accepted;
            dialog.PrintDocument(pages,name);
        }
    }
}
