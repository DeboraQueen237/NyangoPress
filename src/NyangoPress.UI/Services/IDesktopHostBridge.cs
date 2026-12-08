namespace NyangoPress.UI.Services;

public sealed record StationConfigModel
{
    public string StationName { get; init; } = "Poste Comptoir Principal";
    public string StationRoleHint { get; init; } = "Comptoir & Caisse";
    public string ApiBaseUrl { get; init; } = "http://localhost:5059";
    public bool AutoStartLocalApi { get; init; } = true;
    public bool MinimizeToTrayOnClose { get; init; } = false;
    public bool EnableDesktopNotifications { get; init; } = true;
    public bool EnableSoundAlerts { get; init; } = true;
    public string ThermalPrinterName { get; init; } = "Imprimante 80mm par défaut";
}

public interface IDesktopHostBridge
{
    bool IsNativeDesktop { get; }
    string PlatformLabel { get; }
    string AppVersion { get; }

    event Action<string>? OnShortcutRequested;
    event Action? OnConfigChanged;

    Task<StationConfigModel> GetStationConfigAsync();
    Task SaveStationConfigAsync(StationConfigModel config);
    Task<bool> TestApiConnectionAsync(string? baseUrl = null, CancellationToken ct = default);
    Task<bool> SaveAndOpenFileAsync(string suggestedFileName, byte[] content, bool openAfterSave = true);
    void ShowDesktopToast(string title, string message, string level = "info");
    Task PrintAsync();
    void RaiseShortcut(string shortcut);
}

public sealed class DefaultDesktopHostBridge : IDesktopHostBridge
{
    private StationConfigModel _config = new();

    public bool IsNativeDesktop => false;
    public string PlatformLabel => "UI Host";
    public string AppVersion => "1.0.0";

    public event Action<string>? OnShortcutRequested;
    public event Action? OnConfigChanged;

    public Task<StationConfigModel> GetStationConfigAsync() => Task.FromResult(_config);

    public Task SaveStationConfigAsync(StationConfigModel config)
    {
        _config = config;
        OnConfigChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task<bool> TestApiConnectionAsync(string? baseUrl = null, CancellationToken ct = default)
        => Task.FromResult(true);

    public Task<bool> SaveAndOpenFileAsync(string suggestedFileName, byte[] content, bool openAfterSave = true)
        => Task.FromResult(false);

    public void ShowDesktopToast(string title, string message, string level = "info") { }

    public Task PrintAsync() => Task.CompletedTask;

    public void RaiseShortcut(string shortcut) => OnShortcutRequested?.Invoke(shortcut);
}
