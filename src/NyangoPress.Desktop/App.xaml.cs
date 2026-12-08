using System.Windows;
using System.Windows.Threading;
using NyangoPress.Desktop.Services;

namespace NyangoPress.Desktop;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Garantit que les chemins relatifs (wwwroot\index.html, Api\, Assets\) fonctionnent
        // quel que soit le répertoire de travail (raccourci Bureau, terminal, Menu Démarrer).
        Environment.CurrentDirectory = AppContext.BaseDirectory;

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        DesktopDiagnostics.LogInfo("Startup", $"Démarrage NyangoPress Desktop depuis {AppContext.BaseDirectory}");
        base.OnStartup(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        DesktopDiagnostics.LogError("UI Dispatcher", e.Exception);
        System.Windows.MessageBox.Show(
            $"Une erreur inattendue est survenue au démarrage ou dans l'interface NyangoPress Desktop :\n\n" +
            $"{e.Exception.GetType().Name} : {e.Exception.Message}\n\n" +
            $"Consultez le journal détaillé : {DesktopDiagnostics.LogFilePath}",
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
