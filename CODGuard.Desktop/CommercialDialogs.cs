using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace CODGuard.Desktop;

internal static class CommercialDialogs
{
    public static string[]? Secrets(string heading,params string[] labels)
    {
        var panel=new StackPanel{Margin=new Thickness(22)};
        var boxes=labels.Select(label=>
        {
            panel.Children.Add(new TextBlock{Text=UiText.Get(label)});
            var entry=new PasswordBox{Margin=new Thickness(0,5,0,14),MinHeight=34,MaxLength=256};
            panel.Children.Add(entry);return entry;
        }).ToArray();
        var button=new Button{Content=UiText.Get("Continue"),IsDefault=true,HorizontalAlignment=HorizontalAlignment.Left};
        panel.Children.Add(button);
        var window=new Window{Title=UiText.Get(heading),Content=panel,Width=430,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize};
        if(System.Windows.Application.Current.MainWindow is {IsLoaded:true} owner)window.Owner=owner;
        button.Click+=(_,_)=>window.DialogResult=true;
        window.Loaded+=(_,_)=>boxes[0].Focus();
        return window.ShowDialog()==true?boxes.Select(x=>x.Password).ToArray():null;
    }
    public static string? ConfirmPhrase(string phrase,string explanation)
    {
        var entry=new TextBox{Margin=new Thickness(0,10,0,8)};
        var ok=new Button{Content=UiText.Get("Delete workspace"),IsDefault=true,IsEnabled=false};
        var panel=new StackPanel{Margin=new Thickness(22)};
        panel.Children.Add(new TextBlock{Text=UiText.Get(explanation),MaxWidth=420});
        panel.Children.Add(new TextBlock{Text=phrase,FontWeight=FontWeights.Bold,Margin=new Thickness(0,10,0,0)});
        panel.Children.Add(entry);panel.Children.Add(ok);
        var window=new Window{Title=UiText.Get("Delete workspace"),Width=470,SizeToContent=SizeToContent.Height,Content=panel,
            Owner=System.Windows.Application.Current.MainWindow,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        entry.TextChanged+=(_,_)=>ok.IsEnabled=entry.Text==phrase;
        ok.Click+=(_,_)=>window.DialogResult=true;
        return window.ShowDialog()==true?entry.Text:null;
    }
    public static void SupportPackage(string path)
    {
        var data=System.Text.Json.JsonSerializer.Serialize(new
        {
            product="CODGuard LK",version=typeof(App).Assembly.GetName().Version?.ToString(),createdUtc=DateTime.UtcNow,
            windows=Environment.OSVersion.Version.ToString(),runtime=Environment.Version.ToString(),architecture=System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
            schema=CODGuard.Infrastructure.Database.CurrentVersion
        },new System.Text.Json.JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(path,data);
    }
}
