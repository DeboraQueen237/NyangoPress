using System.Windows;

namespace NyangoPress.Setup;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)
                         || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            var confirm = System.Windows.MessageBox.Show(
                "Voulez-vous désinstaller complètement NyangoPress Desktop de cet ordinateur ?",
                "Désinstallation NyangoPress Desktop",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm == MessageBoxResult.Yes)
            {
                InstallerEngine.Uninstall(null);
                System.Windows.MessageBox.Show(
                    "NyangoPress Desktop a été désinstallé avec succès.",
                    "Désinstallation terminée",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            Shutdown();
            return;
        }

        if (e.Args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase)
                         || a.Equals("/S", StringComparison.OrdinalIgnoreCase)))
        {
            await InstallerEngine.InstallAsync(new InstallOptions(), new Progress<(int, string)>());
            Shutdown();
            return;
        }

        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
