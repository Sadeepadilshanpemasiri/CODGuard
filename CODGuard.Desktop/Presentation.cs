using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CODGuard.Desktop;

public sealed class Presentation
{
    private readonly ResourceManager labels = new("CODGuard.Desktop.Resources.Labels", typeof(Presentation).Assembly);
    private CultureInfo culture = CultureInfo.GetCultureInfo("en");
    public string Text(string key) => labels.GetString(key, culture) ?? UiText.Get(key);

    public void Apply(string language, string theme)
    {
        culture = CultureInfo.GetCultureInfo(language);
        var resources = System.Windows.Application.Current.Resources;
        UiText.Apply(language,resources);
        var set = labels.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, true)!;
        foreach (System.Collections.DictionaryEntry entry in set)
            resources[(string)entry.Key] = Text((string)entry.Key);
        var dark = theme == "Dark";
        Set("BackgroundBrush", dark ? "#10191D" : "#F2F7F6");
        Set("SurfaceBrush", dark ? "#17242A" : "#FFFFFF");
        Set("TextBrush", dark ? "#EFF8F6" : "#122C34");
        Set("MutedBrush", dark ? "#A9BCBF" : "#5B7177");
        Set("BorderBrush", dark ? "#2B3B40" : "#DCE8E6");
        Set("InputBrush", dark ? "#111C21" : "#FAFCFB");
        Set("AccentBrush", dark ? "#58D8BE" : "#087F70");
        Set("SidebarAccentBrush", dark ? "#58D8BE" : "#45D7B9");
        Set("SoftBrush", dark ? "#1D3837" : "#E4F3EF");
        Set("SidebarBrush",dark?"#0B1519":"#102B32");
        Set("NavigationTextBrush",dark?"#B8CCCF":"#C6D8D8");
        Set("NavigationActiveBrush",dark?"#17413E":"#1A4542");
        Set("PrimaryBrush", dark ? "#0B7567" : "#087F70");
        Set("MintBrush", dark ? "#60DCC1" : "#087B65");
        Set("MintSurfaceBrush", dark ? "#153C38" : "#DFF4EC");
        Set("AmberBrush", dark ? "#FFC17E" : "#965019");
        Set("AmberSurfaceBrush", dark ? "#493225" : "#FFF0E0");
        var hero = new LinearGradientBrush(dark ? Color.FromRgb(17,60,59) : Color.FromRgb(10,112,94),
            dark ? Color.FromRgb(24,45,58) : Color.FromRgb(21,65,83), 18);
        hero.Freeze();
        resources["DashboardHeroBrush"] = hero;
        Set("ErrorBrush", dark ? "#FCA5A5" : "#B91C1C");
        void Set(string key, string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            resources[key] = brush;
        }
    }
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }
}

public sealed class Command(Action<object?> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}
