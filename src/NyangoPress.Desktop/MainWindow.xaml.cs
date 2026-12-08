using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Desktop.Services;
using NyangoPress.UI.Services;
using WinForms = System.Windows.Forms;

namespace NyangoPress.Desktop;

public partial class MainWindow : Window
{
    private readonly ServiceProvider _serviceProvider;
    private readonly WpfDesktopHostBridge _hostBridge;
    private readonly ApiProcessSupervisor _supervisor;
    private readonly WinForms.NotifyIcon _trayIcon;
    private bool _forceQuit;

    public MainWindow()
    {
        _hostBridge = new WpfDesktopHostBridge();
        _supervisor = new ApiProcessSupervisor();

        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
        services.AddSingleton<IDesktopHostBridge>(_hostBridge);
        services.AddNyangoPressUi(_hostBridge.CurrentConfig.ApiBaseUrl);

        _serviceProvider = services.BuildServiceProvider();
        Resources.Add("services", _serviceProvider);

        InitializeComponent();

        _trayIcon = CreateTrayIcon();
        _hostBridge.AttachHost(BlazorHost, _trayIcon);
        _hostBridge.OnConfigChanged += HandleConfigChanged;

        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var cfg = _hostBridge.CurrentConfig;
            SplashStatusText.Text = $"Connexion à {cfg.ApiBaseUrl}...";

            var ok = await _supervisor.EnsureApiRunningAsync(cfg.ApiBaseUrl, cfg.AutoStartLocalApi);
            UpdateStatusUi(ok, _supervisor.LastStatusMessage);

            SplashOverlay.Visibility = Visibility.Collapsed;

            if (ok)
            {
                _hostBridge.ShowDesktopToast("Prêt", $"{cfg.StationName} connecté ({cfg.ApiBaseUrl}).");
            }
            else
            {
                _hostBridge.ShowDesktopToast("Mode hors ligne", _supervisor.LastStatusMessage, "warning");
            }
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError("MainWindow_Loaded", ex);
            SplashOverlay.Visibility = Visibility.Collapsed;
            UpdateStatusUi(false, $"Erreur d'initialisation : {ex.Message}");
        }
    }

    private void HandleConfigChanged()
    {
        Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                var cfg = _hostBridge.CurrentConfig;
                var ok = await _supervisor.IsHealthyAsync(cfg.ApiBaseUrl);
                UpdateStatusUi(ok, ok ? $"Serveur API connecté ({cfg.ApiBaseUrl})" : $"Serveur inaccessible ({cfg.ApiBaseUrl})");
            }
            catch (Exception ex)
            {
                DesktopDiagnostics.LogError("HandleConfigChanged", ex);
            }
        });
    }

    private void UpdateStatusUi(bool healthy, string text)
    {
        StatusDot.Fill = healthy
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44));
        HeaderStatusText.Text = $"· {_hostBridge.CurrentConfig.StationName} · {text}";
    }

    private WinForms.NotifyIcon CreateTrayIcon()
    {
        Icon icon = SystemIcons.Application;
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo?.Stream is not null)
            {
                icon = new Icon(streamInfo.Stream);
            }
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("CreateTrayIcon", ex);
        }
        catch (InvalidOperationException ex)
        {
            DesktopDiagnostics.LogError("CreateTrayIcon", ex);
        }

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Ouvrir NyangoPress Desktop", null, (_, _) => RestoreWindow());
        menu.Items.Add("Caisse rapide (F2)", null, (_, _) => { RestoreWindow(); _hostBridge.RaiseShortcut("f2"); });
        menu.Items.Add("Nouveau dépôt (F3)", null, (_, _) => { RestoreWindow(); _hostBridge.RaiseShortcut("f3"); });
        menu.Items.Add("Atelier Kanban (F4)", null, (_, _) => { RestoreWindow(); _hostBridge.RaiseShortcut("f4"); });
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quitter complètement", null, (_, _) => QuitApplication());

        var tray = new WinForms.NotifyIcon
        {
            Icon = icon,
            Visible = true,
            Text = "NyangoPress Desktop — Pressing Connecté",
            ContextMenuStrip = menu
        };
        tray.DoubleClick += (_, _) => RestoreWindow();
        return tray;
    }

    private void RestoreWindow()
    {
        Dispatcher.BeginInvoke(() =>
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        });
    }

    private void QuitApplication()
    {
        Dispatcher.BeginInvoke(() =>
        {
            _forceQuit = true;
            Close();
        });
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_forceQuit && _hostBridge.CurrentConfig.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            _hostBridge.ShowDesktopToast("Réduit dans la barre", "NyangoPress continue de fonctionner en arrière-plan.");
            return;
        }

        _hostBridge.OnConfigChanged -= HandleConfigChanged;
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _hostBridge.Dispose();
        _supervisor.Dispose();
        _serviceProvider.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key == Key.K)
        {
            _hostBridge.RaiseShortcut("ctrl+k");
            e.Handled = true;
        }
        else if (e.Key == Key.F2) { _hostBridge.RaiseShortcut("f2"); e.Handled = true; }
        else if (e.Key == Key.F3) { _hostBridge.RaiseShortcut("f3"); e.Handled = true; }
        else if (e.Key == Key.F4) { _hostBridge.RaiseShortcut("f4"); e.Handled = true; }
        else if (e.Key == Key.F5) { _hostBridge.RaiseShortcut("f5"); e.Handled = true; }
    }

    private void QuickCaisse_Click(object sender, RoutedEventArgs e) => _hostBridge.RaiseShortcut("f2");
    private void QuickOrder_Click(object sender, RoutedEventArgs e) => _hostBridge.RaiseShortcut("f3");
    private void QuickCommand_Click(object sender, RoutedEventArgs e) => _hostBridge.RaiseShortcut("ctrl+k");
    private async void QuickPrint_Click(object sender, RoutedEventArgs e) => await _hostBridge.PrintAsync();
}
