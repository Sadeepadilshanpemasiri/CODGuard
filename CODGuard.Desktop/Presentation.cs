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
        Set("BackgroundBrush", dark ? "#101521" : "#F3F5FA");
        Set("SurfaceBrush", dark ? "#191F2E" : "#FFFFFF");
        Set("TextBrush", dark ? "#F3F5FC" : "#1D253B");
        Set("MutedBrush", dark ? "#ADB7CF" : "#58647D");
        Set("BorderBrush", dark ? "#303A50" : "#DFE5F0");
        Set("InputBrush", dark ? "#131929" : "#F8FAFE");
        Set("AccentBrush", dark ? "#A9A9FF" : "#4D48B9");
        Set("SoftBrush", dark ? "#28294A" : "#EBEBFC");
        Set("SidebarBrush",dark?"#151B29":"#FFFFFF");
        Set("NavigationTextBrush",dark?"#C2CBE0":"#46536D");
        Set("NavigationActiveBrush",dark?"#292B4F":"#ECEDFE");
        Set("PrimaryBrush", dark ? "#5146B9" : "#4F46BD");
        Set("MintBrush", dark ? "#79E5CB" : "#087964");
        Set("MintSurfaceBrush", dark ? "#143A39" : "#DCF5EC");
        Set("AmberBrush", dark ? "#FFC17E" : "#965019");
        Set("AmberSurfaceBrush", dark ? "#493225" : "#FFF0E0");
        var hero = new LinearGradientBrush(dark ? Color.FromRgb(36,35,85) : Color.FromRgb(47,45,109),
            dark ? Color.FromRgb(25,55,71) : Color.FromRgb(43,73,123), 18);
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
