using System.IO;
using System.Text.Json;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Configuration locale du poste NyangoPress Desktop (connexion directe MySQL 8.0 partagée,
/// thème visuel Royal Atelier, imprimante et canaux de messagerie automatique).
/// </summary>
public sealed record DesktopSettings
{
    public string StationName { get; init; } = "Poste Comptoir Principal";
    public string MySqlConnectionString { get; init; } =
        "Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;";
    public bool AutoStartLocalMySql { get; init; } = true;
    public bool DarkTheme { get; init; }
    public string Language { get; init; } = "fr";
    public bool MinimizeToTrayOnClose { get; init; }
    public bool EnableDesktopNotifications { get; init; } = true;
    public string ThermalPrinterName { get; init; } = "Imprimante 80mm par défaut";

    // Messagerie automatique réelle (SMTP / WhatsApp / SMS)
    public string SmtpHost { get; init; } = "localhost";
    public int SmtpPort { get; init; } = 1025;
    public string SmtpUsername { get; init; } = string.Empty;
    public string SmtpPassword { get; init; } = string.Empty;
    public string SmtpFromAddress { get; init; } = "no-reply@nyangopress.cm";
    public bool SmtpUseStartTls { get; init; }
    public string WhatsAppPhoneNumberId { get; init; } = string.Empty;
    public string WhatsAppAccessToken { get; init; } = string.Empty;
    public string SmsUsername { get; init; } = string.Empty;
    public string SmsApiKey { get; init; } = string.Empty;
}

public static class DesktopSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static string AppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyangoPress");

    public static string SettingsFilePath => Path.Combine(AppDataRoot, "desktop-settings.json");

    public static string StorageRoot => Path.Combine(AppDataRoot, "storage");

    public static DesktopSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var loaded = JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(SettingsFilePath), JsonOptions);
                if (loaded is not null) return loaded;
            }

            var adjacent = Path.Combine(AppContext.BaseDirectory, "desktop-settings.json");
            if (File.Exists(adjacent))
            {
                var loaded = JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(adjacent), JsonOptions);
                if (loaded is not null) return loaded;
            }
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("LoadDesktopSettings", ex);
        }
        catch (JsonException ex)
        {
            DesktopDiagnostics.LogError("LoadDesktopSettings", ex);
        }

        return new DesktopSettings();
    }

    public static void Save(DesktopSettings settings)
    {
        Directory.CreateDirectory(AppDataRoot);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json);
    }
}
