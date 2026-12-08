using System.Windows;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Gestionnaire dynamique du thème Royal Atelier (Clair / Sombre) en pur WPF natif.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }

    public static void ApplyTheme(bool dark)
    {
        IsDark = dark;
        var app = System.Windows.Application.Current;
        if (app is null) return;

        var targetUri = dark
            ? new Uri("Themes/ThemeColorsDark.xaml", UriKind.Relative)
            : new Uri("Themes/ThemeColorsLight.xaml", UriKind.Relative);

        var merged = app.Resources.MergedDictionaries;
        var existing = merged.FirstOrDefault(d =>
            d.Source is not null && d.Source.OriginalString.Contains("ThemeColors", StringComparison.OrdinalIgnoreCase));

        var newDict = new ResourceDictionary { Source = targetUri };
        if (existing is not null)
        {
            var idx = merged.IndexOf(existing);
            merged[idx] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }
    }
}
