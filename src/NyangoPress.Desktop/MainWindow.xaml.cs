using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NyangoPress.Desktop.Services;
using NyangoPress.Desktop.Views;
using Forms = System.Windows.Forms;

namespace NyangoPress.Desktop;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, System.Windows.Controls.UserControl> _views = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _toastTimer;
    private Forms.NotifyIcon? _trayIcon;
    private bool _forceExit;
    private string _activeRoute = "dashboard";

    public MainWindow()
    {
        InitializeComponent();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => StatusClockText.Text = DateTime.Now.ToString("dddd dd MMMM yyyy · HH:mm:ss");
        _clockTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBanner.Visibility = Visibility.Collapsed;
        };

        DesktopUi.NavigateRequested = route => Dispatcher.Invoke(() => NavigateTo(route));
        DesktopUi.ToastRequested = (title, body, level) => Dispatcher.Invoke(() => ShowToast(title, body, level));
        DesktopUi.ThemeToggled = () => Dispatcher.Invoke(ToggleTheme);
        DesktopUi.LogoutRequested = () => Dispatcher.Invoke(SignOutToLogin);
        DesktopUi.LoginSucceeded = () => Dispatcher.Invoke(EnterAuthenticatedShell);
        ThemeManager.ThemeChanged += dark => Dispatcher.Invoke(() => UpdateThemeToggleCaption(dark));

        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        InitializeTrayIcon();
        await BootHostAsync();
    }

    private async Task BootHostAsync()
    {
        SplashLayer.Visibility = Visibility.Visible;
        LoginLayer.Visibility = Visibility.Collapsed;
        ShellLayer.Visibility = Visibility.Collapsed;
        SplashErrorPanel.Visibility = Visibility.Collapsed;
        SplashProgress.IsIndeterminate = true;
        SplashStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(94, 234, 212));

        var host = App.AppHost;
        if (host is null)
        {
            SplashStatusText.Text = "Erreur interne : hôte Desktop non initialisé.";
            return;
        }

        SplashMySqlBox.Text = host.Settings.MySqlConnectionString;
        UpdateThemeToggleCaption(host.Settings.DarkTheme);
        StatusStationText.Text = $"{host.Settings.StationName} · 100 % Bureau Natif";

        try
        {
            SplashStatusText.Text = "Vérification et démarrage de la base MySQL 8.0 partagée...";
            var (ok, status) = await host.InitializeAndStartAsync();
            if (!ok)
            {
                DesktopDiagnostics.LogInfo("BootHost", $"Échec MySQL : {status}");
                ShowSplashError(status);
                return;
            }

            DesktopDiagnostics.LogInfo("BootHost", $"MySQL & services Desktop initialisés : {status}");
            StatusMySqlText.Text = status;
            MySqlLed.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(21, 128, 61));

            host.EventBus.ToastRequested += (title, body, level) =>
                Dispatcher.Invoke(() => ShowToast(title, body, level, pushTray: true));
            host.Session.SessionChanged += () => Dispatcher.Invoke(RefreshSessionLabels);

            ShowLoginScreen();
            DesktopDiagnostics.LogInfo("BootHost", "Écran de connexion Royal Atelier affiché et prêt.");
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError("BootHost", ex);
            ShowSplashError($"Impossible d'initialiser MySQL 8.0 : {ex.Message}");
        }
    }

    private void ShowSplashError(string message)
    {
        SplashProgress.IsIndeterminate = false;
        SplashStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 113, 113));
        SplashStatusText.Text = message;
        SplashErrorPanel.Visibility = Visibility.Visible;
        MySqlLed.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
    }

    private async void OnSplashRetryClick(object sender, RoutedEventArgs e)
    {
        var updated = DesktopSettingsStore.Load() with
        {
            MySqlConnectionString = SplashMySqlBox.Text.Trim()
        };
        DesktopSettingsStore.Save(updated);
        SplashRetryBtn.IsEnabled = false;
        try
        {
            var (ok, status) = await App.RebuildHostAsync(updated);
            if (!ok)
            {
                ShowSplashError(status);
                return;
            }
            StatusMySqlText.Text = status;
            MySqlLed.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(21, 128, 61));
            App.AppHost!.EventBus.ToastRequested += (title, body, level) =>
                Dispatcher.Invoke(() => ShowToast(title, body, level, pushTray: true));
            ShowLoginScreen();
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError("SplashRetry", ex);
            ShowSplashError($"Erreur MySQL 8.0 : {ex.Message}");
        }
        finally
        {
            SplashRetryBtn.IsEnabled = true;
        }
    }

    private void OnOpenLogClick(object sender, RoutedEventArgs e)
    {
        if (File.Exists(DesktopDiagnostics.LogFilePath))
            DesktopDocumentHelper.OpenExternal(DesktopDiagnostics.LogFilePath);
    }

    private void ShowLoginScreen()
    {
        SplashLayer.Visibility = Visibility.Collapsed;
        ShellLayer.Visibility = Visibility.Collapsed;
        LoginLayer.Visibility = Visibility.Visible;
        LoginContentHost.Content = new LoginView();
    }

    private void EnterAuthenticatedShell()
    {
        RefreshSessionLabels();
        ApplyRoleVisibility(DesktopUi.Host.Session.Role);

        _views.Clear();
        LoginLayer.Visibility = Visibility.Collapsed;
        SplashLayer.Visibility = Visibility.Collapsed;
        ShellLayer.Visibility = Visibility.Visible;

        NavigateTo("dashboard");
        ShowToast("Session ouverte", $"Bienvenue {DesktopUi.Host.Session.FullName} sur NyangoPress Desktop.", "success");
    }

    private void RefreshSessionLabels()
    {
        var session = DesktopUi.Host.Session;
        UserNameText.Text = string.IsNullOrWhiteSpace(session.FullName) ? "Personnel Pressing" : session.FullName;
        UserRoleBadgeText.Text = $"Rôle : {session.Role ?? "Personnel"}";
    }

    private void ApplyRoleVisibility(string? role)
    {
        var isAdminOrManager = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase);
        var isDriver = string.Equals(role, "Driver", StringComparison.OrdinalIgnoreCase);

        NavCatalog.Visibility = isAdminOrManager ? Visibility.Visible : Visibility.Collapsed;
        NavInventory.Visibility = isAdminOrManager || string.Equals(role, "Operator", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible : Visibility.Collapsed;
        NavSettings.Visibility = isAdminOrManager ? Visibility.Visible : Visibility.Collapsed;
        NavPos.Visibility = isDriver ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SignOutToLogin()
    {
        DesktopUi.Host.Session.SignOut();
        _views.Clear();
        ShowLoginScreen();
    }

    private void NavigateTo(string route)
    {
        _activeRoute = route;
        var (title, subtitle, view) = ResolveView(route);
        PageTitleText.Text = title;
        PageSubtitleText.Text = subtitle;
        MainContentHost.Content = view;
        HighlightNavButton(route);

        if (view is IRefreshableView refreshable)
        {
            _ = DesktopUi.RunSafeAsync(refreshable.RefreshAsync, $"Refresh:{route}");
        }
    }

    private (string Title, string Subtitle, System.Windows.Controls.UserControl View) ResolveView(string route)
    {
        if (!_views.TryGetValue(route, out var control))
        {
            control = route.ToLowerInvariant() switch
            {
                "dashboard" => new DashboardView(),
                "pos" => new PosOrderView(),
                "orders" => new OrdersView(),
                "customers" => new CustomersView(),
                "catalog" => new CatalogView(),
                "production" => new ProductionView(),
                "storage" => new StorageView(),
                "delivery" => new DeliveryView(),
                "inventory" => new InventorySuppliersView(),
                "notifications" => new NotificationsView(),
                "settings" => new SettingsView(),
                "profile" => new ProfileView(),
                _ => new DashboardView()
            };
            _views[route] = control;
        }

        return route.ToLowerInvariant() switch
        {
            "dashboard" => ("Tableau de bord", "Indicateurs clés, dépôts récents et raccourcis comptoir", control),
            "pos" => ("Caisse & Nouveau Dépôt", "Sélection visuelle des vêtements, calcul FCFA, tickets & factures QR", control),
            "orders" => ("Commandes, Factures & Retraits", "Suivi complet, codes uniques, QR codes, PDF A4 / 80 mm / Étiquettes", control),
            "customers" => ("Fichier Clients & Entreprises B2B", "Coordonnées, préférences WhatsApp / SMS / E-mail et historique", control),
            "catalog" => ("Catalogue Vêtements, Tarifs & Promotions", "Gestion visuelle des habits (illustrations & photos) et grille tarifaire", control),
            "production" => ("Atelier de Production & Scan QR", "Progression des pièces par étape de traitement et contrôle qualité", control),
            "storage" => ("Rangement & Plan des Portants", "Affectation rapide sur cintres libres, rangement auto et libération", control),
            "delivery" => ("Livraisons, Tournées & Suivi GPS", "Position livreur temps réel, lien carte client et validation OTP", control),
            "inventory" => ("Stocks, Fournisseurs, Équipements & Détachage", "Consommables, bons de commande PDF, maintenance et guide détachage", control),
            "notifications" => ("Notifications & Rappels Automatiques", "Journal Outbox MySQL (E-mail, WhatsApp, SMS, In-App) et campagnes", control),
            "settings" => ("Paramètres, Comptes Personnel & MySQL 8.0", "Gestion des comptes employés, base partagée réseau local, thème, SMTP/WhatsApp/SMS et audit", control),
            "profile" => ("Mon Profil & Sécurité", "Modifier mes informations personnelles, ma photo et mon mot de passe", control),
            _ => ("Tableau de bord", "Vue générale", control)
        };
    }

    private void HighlightNavButton(string activeRoute)
    {
        var normal = (Style)FindResource("NavMenuButton");
        var active = (Style)FindResource("NavMenuButtonActive");

        foreach (var child in SidebarMenuPanel.Children)
        {
            if (child is System.Windows.Controls.Button btn && btn.Tag is string tag)
            {
                btn.Style = tag.Equals(activeRoute, StringComparison.OrdinalIgnoreCase) ? active : normal;
            }
        }
    }

    private void ShowToast(string title, string body, string level = "info", bool pushTray = false)
    {
        ToastTitleText.Text = title;
        ToastBodyText.Text = body;

        var accent = level switch
        {
            "error" => System.Windows.Media.Color.FromRgb(239, 68, 68),
            "success" => System.Windows.Media.Color.FromRgb(34, 197, 94),
            "warning" => System.Windows.Media.Color.FromRgb(245, 193, 86),
            _ => System.Windows.Media.Color.FromRgb(45, 212, 191)
        };

        ToastBanner.BorderBrush = new SolidColorBrush(accent);
        ToastTitleText.Foreground = new SolidColorBrush(accent);
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();

        if (pushTray && _trayIcon is not null && DesktopUi.Host.Settings.EnableDesktopNotifications)
        {
            _trayIcon.ShowBalloonTip(3500, title, body, Forms.ToolTipIcon.Info);
        }
    }

    private void ToggleTheme()
    {
        var nextDark = !ThemeManager.IsDark;
        ThemeManager.ApplyTheme(nextDark);
        UpdateThemeToggleCaption(nextDark);

        var saved = DesktopSettingsStore.Load() with { DarkTheme = nextDark };
        DesktopSettingsStore.Save(saved);
    }

    private void UpdateThemeToggleCaption(bool isDark)
        => ThemeToggleBtn.Content = isDark ? "☀️ Mode Clair" : "🌙 Mode Sombre";

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string route })
            NavigateTo(route);
    }

    private void OnQuickNewOrderClick(object sender, RoutedEventArgs e) => NavigateTo("pos");

    private void OnBellClick(object sender, RoutedEventArgs e) => NavigateTo("notifications");

    private void OnToggleThemeClick(object sender, RoutedEventArgs e) => ToggleTheme();

    private void OnLogoutClick(object sender, RoutedEventArgs e) => SignOutToLogin();

    private void OnOpenProfileClick(object sender, RoutedEventArgs e) => NavigateTo("profile");

    private void OnRefreshActiveViewClick(object sender, RoutedEventArgs e)
    {
        if (MainContentHost.Content is IRefreshableView refreshable)
            _ = DesktopUi.RunSafeAsync(refreshable.RefreshAsync, "ManualRefresh", RefreshActiveViewBtn);
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (ShellLayer.Visibility != Visibility.Visible) return;

        switch (e.Key)
        {
            case Key.F2:
                NavigateTo("pos");
                e.Handled = true;
                break;
            case Key.F3:
                NavigateTo("orders");
                e.Handled = true;
                break;
            case Key.F4:
                NavigateTo("customers");
                e.Handled = true;
                break;
            case Key.F5:
                NavigateTo("storage");
                e.Handled = true;
                break;
            case Key.F6:
                NavigateTo("production");
                e.Handled = true;
                break;
            case Key.D when Keyboard.Modifiers == ModifierKeys.Control:
                ToggleTheme();
                e.Handled = true;
                break;
        }
    }

    private void InitializeTrayIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            var trayIcon = File.Exists(iconPath) ? new Icon(iconPath) : SystemIcons.Application;

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Ouvrir NyangoPress", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
            menu.Items.Add("Nouveau dépôt (Caisse)", null, (_, _) => Dispatcher.Invoke(() => { RestoreFromTray(); NavigateTo("pos"); }));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quitter NyangoPress", null, (_, _) => Dispatcher.Invoke(() =>
            {
                _forceExit = true;
                Close();
            }));

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = trayIcon,
                Text = "NyangoPress Desktop — Pressing Professionnel",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("TrayIcon", ex);
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        var minimizeToTray = DesktopSettingsStore.Load().MinimizeToTrayOnClose;
        if (!_forceExit && minimizeToTray)
        {
            e.Cancel = true;
            Hide();
            _trayIcon?.ShowBalloonTip(2500, "NyangoPress Desktop", "L'application reste active dans la zone de notification.", Forms.ToolTipIcon.Info);
            return;
        }

        _clockTimer.Stop();
        _toastTimer.Stop();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }
}
