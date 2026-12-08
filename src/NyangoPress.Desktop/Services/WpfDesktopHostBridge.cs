using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using NyangoPress.UI.Services;
using WinForms = System.Windows.Forms;

namespace NyangoPress.Desktop.Services;

public sealed class WpfDesktopHostBridge : IDesktopHostBridge, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static readonly string ConfigFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyangoPress",
        "desktop-config.json");

    private readonly HttpClient _healthHttp = new() { Timeout = TimeSpan.FromMilliseconds(2500) };
    private BlazorWebView? _webView;
    private WinForms.NotifyIcon? _trayIcon;
    private StationConfigModel _config;

    public WpfDesktopHostBridge()
    {
        _config = LoadConfigSync();
    }

    public bool IsNativeDesktop => true;
    public string PlatformLabel => "Windows Desktop";
    public string AppVersion => "1.0.0";

    public event Action<string>? OnShortcutRequested;
    public event Action? OnConfigChanged;

    public void AttachHost(BlazorWebView webView, WinForms.NotifyIcon? trayIcon)
    {
        _webView = webView;
        _trayIcon = trayIcon;
    }

    public StationConfigModel CurrentConfig => _config;

    public Task<StationConfigModel> GetStationConfigAsync() => Task.FromResult(_config);

    public async Task SaveStationConfigAsync(StationConfigModel config)
    {
        _config = config;
        var dir = Path.GetDirectoryName(ConfigFilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(ConfigFilePath, JsonSerializer.Serialize(config, JsonOptions));
        OnConfigChanged?.Invoke();
    }

    public async Task<bool> TestApiConnectionAsync(string? baseUrl = null, CancellationToken ct = default)
    {
        try
        {
            var url = (baseUrl ?? _config.ApiBaseUrl).TrimEnd('/') + "/health/ready";
            using var resp = await _healthHttp.GetAsync(url, ct);
            return resp.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            DesktopDiagnostics.LogError("TestApiConnection", ex);
            return false;
        }
        catch (TaskCanceledException ex)
        {
            DesktopDiagnostics.LogError("TestApiConnection", ex);
            return false;
        }
    }

    public Task<bool> SaveAndOpenFileAsync(string suggestedFileName, byte[] content, bool openAfterSave = true)
    {
        var app = System.Windows.Application.Current;
        if (app is null) return Task.FromResult(false);

        return app.Dispatcher.InvokeAsync(() =>
        {
            var ext = Path.GetExtension(suggestedFileName).TrimStart('.');
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = suggestedFileName,
                DefaultExt = string.IsNullOrEmpty(ext) ? "pdf" : ext,
                Filter = ext.Equals("xlsx", StringComparison.OrdinalIgnoreCase)
                    ? "Excel (*.xlsx)|*.xlsx|Tous les fichiers (*.*)|*.*"
                    : ext.Equals("csv", StringComparison.OrdinalIgnoreCase)
                        ? "CSV (*.csv)|*.csv|Tous les fichiers (*.*)|*.*"
                        : "PDF (*.pdf)|*.pdf|Tous les fichiers (*.*)|*.*"
            };

            if (dlg.ShowDialog() != true) return false;
            File.WriteAllBytes(dlg.FileName, content);

            if (openAfterSave)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    DesktopDiagnostics.LogError("OpenSavedFile", ex);
                }
                catch (InvalidOperationException ex)
                {
                    DesktopDiagnostics.LogError("OpenSavedFile", ex);
                }
            }
            return true;
        }).Task;
    }

    public void ShowDesktopToast(string title, string message, string level = "info")
    {
        if (!_config.EnableDesktopNotifications || _trayIcon is null) return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var icon = level.ToLowerInvariant() switch
            {
                "error" => WinForms.ToolTipIcon.Error,
                "warning" => WinForms.ToolTipIcon.Warning,
                _ => WinForms.ToolTipIcon.Info
            };
            _trayIcon.ShowBalloonTip(4500, $"NyangoPress · {title}", message, icon);
        });
    }

    public Task PrintAsync()
    {
        var app = System.Windows.Application.Current;
        if (app is null) return Task.CompletedTask;

        return app.Dispatcher.InvokeAsync(() =>
        {
            if (_webView?.WebView?.CoreWebView2 is { } core)
            {
                core.ShowPrintUI(Microsoft.Web.WebView2.Core.CoreWebView2PrintDialogKind.Browser);
            }
        }).Task;
    }

    public void RaiseShortcut(string shortcut) => OnShortcutRequested?.Invoke(shortcut);

    private static StationConfigModel LoadConfigSync()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                var loaded = JsonSerializer.Deserialize<StationConfigModel>(File.ReadAllText(ConfigFilePath), JsonOptions);
                if (loaded is not null) return loaded;
            }

            // Fallback sur une config à côté de l'exécutable (générée par l'installateur)
            var localCfg = Path.Combine(AppContext.BaseDirectory, "desktop-config.json");
            if (File.Exists(localCfg))
            {
                var loaded = JsonSerializer.Deserialize<StationConfigModel>(File.ReadAllText(localCfg), JsonOptions);
                if (loaded is not null) return loaded;
            }
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("LoadConfigSync", ex);
        }
        catch (JsonException ex)
        {
            DesktopDiagnostics.LogError("LoadConfigSync", ex);
        }
        return new StationConfigModel();
    }

    public void Dispose() => _healthHttp.Dispose();
}
