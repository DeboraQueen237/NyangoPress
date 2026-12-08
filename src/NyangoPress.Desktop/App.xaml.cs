using System.Windows;
using System.Windows.Threading;
using NyangoPress.Desktop.Services;

namespace NyangoPress.Desktop;

public partial class App : System.Windows.Application
{
    public static DesktopAppHost? AppHost { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        Environment.CurrentDirectory = AppContext.BaseDirectory;

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        var settings = DesktopSettingsStore.Load();
        ThemeManager.ApplyTheme(settings.DarkTheme);

        AppHost = DesktopAppHost.Build(settings);
        DesktopDiagnostics.LogInfo("Startup", $"NyangoPress Pur Desktop démarré (MySQL direct) depuis {AppContext.BaseDirectory}");

        base.OnStartup(e);
    }

    public static async Task<(bool Ok, string StatusMessage)> RebuildHostAsync(DesktopSettings newSettings)
    {
        DesktopSettingsStore.Save(newSettings);
        ThemeManager.ApplyTheme(newSettings.DarkTheme);

        if (AppHost is not null)
        {
            await AppHost.DisposeAsync();
        }

        AppHost = DesktopAppHost.Build(newSettings);
        return await AppHost.InitializeAndStartAsync();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (AppHost is not null)
        {
            await AppHost.DisposeAsync();
            AppHost = null;
        }

        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        DesktopDiagnostics.LogError("UI Dispatcher", e.Exception);
        System.Windows.MessageBox.Show(
            $"Une erreur inattendue est survenue dans NyangoPress Desktop :\n\n" +
            $"{e.Exception.GetType().Name} : {e.Exception.Message}\n\n" +
            $"Journal : {DesktopDiagnostics.LogFilePath}",
            "NyangoPress Desktop — Erreur",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            DesktopDiagnostics.LogError("AppDomain", ex);
            System.Windows.MessageBox.Show(
                $"Erreur critique NyangoPress Desktop :\n\n{ex.GetType().Name} : {ex.Message}\n\nJournal : {DesktopDiagnostics.LogFilePath}",
                "NyangoPress Desktop — Erreur critique",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        DesktopDiagnostics.LogError("TaskScheduler", e.Exception);
        e.SetObserved();
    }
}
