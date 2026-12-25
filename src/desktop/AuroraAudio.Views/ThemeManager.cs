using System.Windows;

namespace AuroraAudio.Views;

/// <summary>Swaps the active palette dictionary (Light/Dark) in the application resources.</summary>
public static class ThemeManager
{
    private const string LightUri = "pack://application:,,,/AuroraAudio.Views;component/Themes/Light.xaml";
    private const string DarkUri = "pack://application:,,,/AuroraAudio.Views;component/Themes/Dark.xaml";

    public static bool IsDark { get; private set; }

    public static void ApplyTheme(bool dark)
    {
        var app = Application.Current;
        if (app == null) return;
        var dict = new ResourceDictionary { Source = new Uri(dark ? DarkUri : LightUri, UriKind.Absolute) };
        var merged = app.Resources.MergedDictionaries;
        int index = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            var src = merged[i].Source?.ToString() ?? string.Empty;
            if (src.EndsWith("Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                src.EndsWith("Dark.xaml", StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }
        if (index >= 0) merged[index] = dict;
        else merged.Insert(0, dict);
        IsDark = dark;
    }
}
