using System.IO;
using System.Windows.Media.Imaging;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Charge en WPF natif les visuels de vêtements (12 illustrations PNG embarquées + photos personnalisées
/// enregistrées dans LocalFileStorage) ainsi que les QR codes PNG générés en mémoire.
/// </summary>
public static class GarmentImageResolver
{
    public sealed record GarmentStylePreset(string Label, string ResourcePath);

    public static IReadOnlyList<GarmentStylePreset> StylePresets { get; } =
    [
        new("Chemise / Polo", "Assets/Garments/shirt.png"),
        new("Costume", "Assets/Garments/suit.png"),
        new("Pantalon / Jean", "Assets/Garments/trousers.png"),
        new("Robe", "Assets/Garments/dress.png"),
        new("Veste / Manteau", "Assets/Garments/coat.png"),
        new("Boubou / Tenue", "Assets/Garments/boubou.png"),
        new("Pull / Maille", "Assets/Garments/sweater.png"),
        new("Jupe", "Assets/Garments/skirt.png"),
        new("Cravate / Accessoire", "Assets/Garments/tie.png"),
        new("Couette / Drap", "Assets/Garments/duvet.png"),
        new("Rideau", "Assets/Garments/curtain.png"),
        new("Tapis", "Assets/Garments/carpet.png")
    ];

    public static BitmapImage? LoadGarmentImage(string? imagePath)
    {
        var normalized = NormalizePath(imagePath);

        // 1. Ressource embarquée WPF (Assets/Garments/*.png)
        if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
        {
            var packUri = new Uri($"pack://application:,,,/NyangoPress.Desktop;component/{normalized}", UriKind.Absolute);
            return TryCreateBitmap(packUri) ?? LoadFallbackShirt();
        }

        // 2. Fichier personnalisé enregistré via LocalFileStorage (ex: catalog/garments/xxx.png)
        var storageCandidate = Path.Combine(DesktopSettingsStore.StorageRoot, normalized.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(storageCandidate))
        {
            return TryCreateFromFile(storageCandidate) ?? LoadFallbackShirt();
        }

        // 3. Chemin absolu direct sur le disque
        if (Path.IsPathRooted(normalized) && File.Exists(normalized))
        {
            return TryCreateFromFile(normalized) ?? LoadFallbackShirt();
        }

        return LoadFallbackShirt();
    }

    public static BitmapImage? FromPngBytes(byte[] pngBytes)
    {
        if (pngBytes is null || pngBytes.Length == 0) return null;
        try
        {
            using var ms = new MemoryStream(pngBytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (NotSupportedException ex)
        {
            DesktopDiagnostics.LogError("FromPngBytes", ex);
            return null;
        }
    }

    public static string NormalizePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Assets/Garments/shirt.png";

        var trimmed = raw.Trim();

        // Compatibilité ascendante avec les anciens chemins SVG enregistrés en base MySQL
        if (trimmed.Contains("/garments/", StringComparison.OrdinalIgnoreCase) && trimmed.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileNameWithoutExtension(trimmed);
            return $"Assets/Garments/{fileName}.png";
        }

        if (trimmed.StartsWith("/api/files/", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed["/api/files/".Length..];
        }

        return trimmed.Replace('\\', '/');
    }

    private static BitmapImage? LoadFallbackShirt()
        => TryCreateBitmap(new Uri("pack://application:,,,/NyangoPress.Desktop;component/Assets/Garments/shirt.png", UriKind.Absolute));

    private static BitmapImage? TryCreateBitmap(Uri uri)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = uri;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("TryCreateBitmap", ex);
            return null;
        }
    }

    private static BitmapImage? TryCreateFromFile(string fullPath)
    {
        try
        {
            var bytes = File.ReadAllBytes(fullPath);
            return FromPngBytes(bytes);
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("TryCreateFromFile", ex);
            return null;
        }
    }
}
