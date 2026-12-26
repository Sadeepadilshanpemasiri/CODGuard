using System.Globalization;
using System.Resources;
using System.Security.Cryptography;
using System.Text;

namespace CODGuard.Desktop;

public static class UiText
{
    private static readonly ResourceManager Resources=new("CODGuard.Desktop.Resources.Commercial",typeof(UiText).Assembly);
    public static CultureInfo Culture {get;private set;}=CultureInfo.GetCultureInfo("en");
    public static string Key(string label)=>"Text_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(label)).AsSpan(0,10));
    public static string Get(string text)=>Resources.GetString(Key(text),Culture)??text;
    public static void Apply(string language,System.Windows.ResourceDictionary resources)
    {
        Culture=CultureInfo.GetCultureInfo(language);
        var entries=Resources.GetResourceSet(CultureInfo.InvariantCulture,true,true);
        if(entries is null)return;
        foreach(System.Collections.DictionaryEntry entry in entries)
            resources[(string)entry.Key]=Resources.GetString((string)entry.Key,Culture)??entry.Value;
    }
}

public sealed class LocalizedTextConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is string text?UiText.Get(text):value;
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>throw new NotSupportedException();
}
