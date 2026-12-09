using System.Windows;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Gestionnaire dynamique du thème Royal Atelier (Clair / Sombre) en pur WPF natif.
/// Met à jour instantanément toutes les ressources DynamicResource dans toute l'application.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }

    public static event Action<bool>? ThemeChanged;

    public static void ApplyTheme(bool dark)
    {
        IsDark = dark;
        var app = System.Windows.Application.Current;
        if (app is null) return;

        var packUri = dark
            ? new Uri("pack://application:,,,/NyangoPress.Desktop;component/Themes/ThemeColorsDark.xaml", UriKind.Absolute)
            : new Uri("pack://application:,,,/NyangoPress.Desktop;component/Themes/ThemeColorsLight.xaml", UriKind.Absolute);

        var newDict = new ResourceDictionary { Source = packUri };
        var merged = app.Resources.MergedDictionaries;
        var existing = merged.FirstOrDefault(d =>
            d.Source is not null && d.Source.OriginalString.Contains("ThemeColors", StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            var idx = merged.IndexOf(existing);
            merged[idx] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }

        // Propagation immédiate des clés dans app.Resources pour garantir l'actualisation
        // de tous les contrôles WPF (DataGrid, TabItem, ComboBox, boutons, cartes) sans redémarrage.
        foreach (var key in newDict.Keys)
        {
            app.Resources[key] = newDict[key];
        }

        ThemeChanged?.Invoke(dark);
    }
}
