using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using WinForms = System.Windows.Forms;

namespace NyangoPress.Setup;

public partial class MainWindow : Window
{
    private int _step;
    private string? _installedDesktopExe;

    public MainWindow()
    {
        InitializeComponent();
        InstallDirBox.Text = InstallerEngine.GetExistingInstallLocation()
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NyangoPress");
        UpdateStepUi();
    }

    private void UpdateStepUi()
    {
        Page0.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        Page1.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Page2.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Page3.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Page4.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;

        var activeBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7C, 0xF0, 0xFA));
        var idleBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x64, 0x74, 0x8B));
        var doneBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E));

        var labels = new[] { NavStep0, NavStep1, NavStep2, NavStep3, NavStep4 };
        var titles = new[]
        {
            "1. Bienvenue",
            "2. Mode & Emplacement",
            "3. Base & Messages Auto",
            "4. Déploiement",
            "5. Terminé"
        };

        for (var i = 0; i < labels.Length; i++)
        {
            var prefix = i < _step ? "✓ " : (i == _step ? "● " : "○ ");
            labels[i].Text = prefix + titles[i];
            labels[i].Foreground = i < _step ? doneBrush : (i == _step ? activeBrush : idleBrush);
            labels[i].FontWeight = i == _step ? FontWeights.SemiBold : FontWeights.Normal;
        }

        BackBtn.Visibility = _step is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Visibility = _step == 3 ? Visibility.Collapsed : Visibility.Visible;
        NextBtn.Content = _step switch
        {
            2 => "Installer maintenant",
            4 => "Terminer",
            _ => "Suivant"
        };
        CancelBtn.Visibility = _step == 4 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0 && _step < 3)
        {
            _step--;
            UpdateStepUi();
        }
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step < 2)
        {
            _step++;
            UpdateStepUi();
            return;
        }

        if (_step == 2)
        {
            _step = 3;
            UpdateStepUi();
            await RunInstallAsync();
            return;
        }

        if (_step == 4)
        {
            if (LaunchNowCheck.IsChecked == true && !string.IsNullOrEmpty(_installedDesktopExe) && File.Exists(_installedDesktopExe))
            {
                Process.Start(new ProcessStartInfo(_installedDesktopExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(_installedDesktopExe)!,
                    UseShellExecute = true
                });
            }
            Close();
        }
    }

    private async Task RunInstallAsync()
    {
        CancelBtn.IsEnabled = false;
        InstallLogBox.Clear();

        var port = int.TryParse(SmtpPortBox.Text.Trim(), out var p) ? p : 1025;
        var opts = new InstallOptions
        {
            Language = LangEn.IsChecked == true ? "en" : "fr",
            InstallDir = InstallDirBox.Text.Trim(),
            IncludeLocalServer = ModeFull.IsChecked == true,
            CreateDesktopShortcut = DesktopShortcutCheck.IsChecked == true,
            CreateStartMenuShortcut = StartMenuShortcutCheck.IsChecked == true,
            StationName = StationNameBox.Text.Trim(),
            ApiBaseUrl = ApiUrlBox.Text.Trim(),
            MySqlConnectionString = MySqlConnBox.Text.Trim(),
            SmtpHost = SmtpHostBox.Text.Trim(),
            SmtpPort = port,
            MirrorNotificationsToMailpit = MirrorMailpitCheck.IsChecked == true
        };

        var progress = new Progress<(int Percent, string Message)>(u =>
        {
            InstallProgress.Value = u.Percent;
            InstallStatusLabel.Text = u.Message;
            InstallLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {u.Message}{Environment.NewLine}");
            InstallLogBox.ScrollToEnd();
        });

        try
        {
            _installedDesktopExe = await Task.Run(() => InstallerEngine.InstallAsync(opts, progress));
            FinishSummaryText.Text =
                $"Dossier : {opts.InstallDir}{Environment.NewLine}" +
                $"Poste : {opts.StationName}{Environment.NewLine}" +
                $"API : {opts.ApiBaseUrl}{(opts.IncludeLocalServer ? " (moteur local inclus)" : "")}{Environment.NewLine}" +
                $"Exécutable : {_installedDesktopExe}";
            _step = 4;
            UpdateStepUi();
        }
        catch (Exception ex)
        {
            InstallLogBox.AppendText($"ERREUR : {ex.Message}{Environment.NewLine}");
            System.Windows.MessageBox.Show(ex.Message, "Erreur d'installation", MessageBoxButton.OK, MessageBoxImage.Error);
            _step = 2;
            CancelBtn.IsEnabled = true;
            UpdateStepUi();
        }
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new WinForms.FolderBrowserDialog
        {
            SelectedPath = InstallDirBox.Text,
            Description = "Choisissez le dossier d'installation de NyangoPress Desktop"
        };
        if (dlg.ShowDialog() == WinForms.DialogResult.OK)
        {
            InstallDirBox.Text = dlg.SelectedPath;
        }
    }

    private async void TestDb_Click(object sender, RoutedEventArgs e)
    {
        DbTestStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5E, 0xEA, 0xD4));
        DbTestStatusText.Text = "Test de connexion MySQL 8.0 en cours...";
        var (ok, detail) = await InstallerEngine.TestMySqlAsync(MySqlConnBox.Text.Trim());
        DbTestStatusText.Foreground = ok
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF8, 0x71, 0x71));
        DbTestStatusText.Text = ok ? $"Connecté : {detail}" : $"Échec : {detail}";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
