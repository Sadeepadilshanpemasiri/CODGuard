using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CODGuard.Infrastructure;
using Microsoft.Win32;

namespace CODGuard.Desktop;

internal static class ActivationWindow
{
    public static bool Open(LicenseAccess access,bool canReadExisting)
    {
        var status=access.Status();
        if(status.Writable)return true;
        var panel=new StackPanel{Margin=new Thickness(26)};
        panel.Children.Add(new TextBlock{Text="CODGuard LK",FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=(Brush)System.Windows.Application.Current.Resources["AccentBrush"]});
        panel.Children.Add(new TextBlock{Text="Activate your device",FontSize=27,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,8)});
        panel.Children.Add(new TextBlock{Text="Send your Device ID to the CODGuard LK owner to request a free 14-day trial or a paid license. Import the license file you receive.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});
        panel.Children.Add(new TextBlock{Text="Device ID",FontWeight=FontWeights.SemiBold});
        var id=new TextBox{Text=status.Installation==Guid.Empty?"Unavailable":status.Installation.ToString("D"),IsReadOnly=true,FontFamily=new FontFamily("Consolas")};panel.Children.Add(id);
        var notice=new TextBlock{Text=status.Message,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,12)};panel.Children.Add(notice);
        var buttons=new WrapPanel();panel.Children.Add(buttons);
        var window=new Window{Title="CODGuard LK · Activation",Width=530,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=(Brush)System.Windows.Application.Current.Resources["SurfaceBrush"],Content=panel,FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI")};
        Button Add(string caption,Action click,bool primary=false)
        {
            var b=new Button{Content=caption,Margin=new Thickness(0,0,8,8)};if(primary)b.Style=(Style)System.Windows.Application.Current.Resources["Primary"];
            b.Click+=(_,_)=>{try{click();}catch(Exception ex){notice.Text=ex.Message;}};buttons.Children.Add(b);return b;
        }
        Add("Copy Device ID",()=>{if(status.Installation==Guid.Empty)throw new ArgumentException("Device ID unavailable.");Clipboard.SetText(id.Text);notice.Text="Device ID copied.";});
        var activate=Add("Import license",()=>{
            var picker=new OpenFileDialog{Filter="CODGuard license (*.codguard)|*.codguard"};
            if(picker.ShowDialog(window)!=true)return;
            access.Import(picker.FileName);var result=access.Status();notice.Text=result.Message;
            if(result.Writable)window.DialogResult=true;
        },true);
        activate.IsEnabled=access.HasPublicKey&&status.Installation!=Guid.Empty;
        if(!access.HasPublicKey)notice.Text="This build requires the owner's public verification key.";
        if(canReadExisting)Add("Open read-only",()=>window.DialogResult=true);
        return window.ShowDialog()==true;
    }
}
