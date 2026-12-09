using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using NyangoPress.Application.Audit;
using NyangoPress.Desktop.Services;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Desktop.Views;

public partial class SettingsView : System.Windows.Controls.UserControl, IRefreshableView
{
    private StaffAccountSummary? _selectedStaff;
    private string _lastCredentialsClipboard = string.Empty;

    public SettingsView()
    {
        InitializeComponent();
        LoadSettingsIntoForm();
    }

    private void LoadSettingsIntoForm()
    {
        var s = DesktopSettingsStore.Load();
        StationNameBox.Text = s.StationName;
        MySqlConnBox.Text = s.MySqlConnectionString;
        AutoStartMySqlCheck.IsChecked = s.AutoStartLocalMySql;
        DarkThemeCheck.IsChecked = s.DarkTheme;
        TrayCheck.IsChecked = s.MinimizeToTrayOnClose;

        SmtpHostBox.Text = s.SmtpHost;
        SmtpPortBox.Text = s.SmtpPort.ToString();
        SmtpUserBox.Text = s.SmtpUsername;
        SmtpPassBox.Password = s.SmtpPassword;
        SmtpTlsCheck.IsChecked = s.SmtpUseStartTls;

        WaPhoneIdBox.Text = s.WhatsAppPhoneNumberId;
        WaTokenBox.Password = s.WhatsAppAccessToken;
        SmsUserBox.Text = s.SmsUsername;
        SmsKeyBox.Password = s.SmsApiKey;
    }

    public async Task RefreshAsync()
    {
        LoadSettingsIntoForm();

        var search = StaffSearchBox.Text?.Trim();
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var accountSvc = sp.GetRequiredService<DesktopAccountService>();
            var auditSvc = sp.GetRequiredService<AuditQueryService>();

            var staff = await accountSvc.ListStaffAsync(search);
            var auditPage = await auditSvc.ListAsync(new AuditQuery(Page: 1, PageSize: 80), CancellationToken.None);
            return (staff, auditPage.Items);
        });

        StaffGrid.ItemsSource = data.staff;
        AuditGrid.ItemsSource = data.Items;
    }

    private async void OnStaffSearchClick(object sender, RoutedEventArgs e)
        => await DesktopUi.RunSafeAsync(RefreshAsync, "SearchStaff");

    private void OnNewStaffClick(object sender, RoutedEventArgs e)
    {
        _selectedStaff = null;
        StaffGrid.SelectedItem = null;
        StaffFormTitle.Text = "Créer un compte employé";
        SaveStaffBtn.Content = "✓ Créer & Envoyer identifiants";
        StaffUserNameBox.IsReadOnly = false;
        StaffUserNameBox.Text = string.Empty;
        StaffFullNameBox.Text = string.Empty;
        StaffEmailBox.Text = string.Empty;
        StaffPhoneBox.Text = string.Empty;
        StaffWhatsAppBox.Text = string.Empty;
        StaffAddressBox.Text = string.Empty;
        StaffCustomPasswordBox.Text = string.Empty;
        StaffCustomPasswordPanel.Visibility = Visibility.Visible;
        StaffRoleCombo.SelectedIndex = 0;
        ResetStaffPwdBtn.Visibility = Visibility.Collapsed;
        ToggleStaffActiveBtn.Visibility = Visibility.Collapsed;
    }

    private void OnStaffSelected(object sender, SelectionChangedEventArgs e)
    {
        if (StaffGrid.SelectedItem is not StaffAccountSummary s) return;

        _selectedStaff = s;
        StaffFormTitle.Text = $"Modifier — {s.FullName} ({s.UserName})";
        SaveStaffBtn.Content = "✓ Enregistrer les modifications";
        StaffUserNameBox.Text = s.UserName;
        StaffUserNameBox.IsReadOnly = true;
        StaffFullNameBox.Text = s.FullName;
        StaffEmailBox.Text = s.Email;
        StaffPhoneBox.Text = s.PhoneNumber ?? string.Empty;
        StaffWhatsAppBox.Text = s.WhatsAppNumber ?? string.Empty;
        StaffAddressBox.Text = s.Address ?? string.Empty;
        StaffCustomPasswordPanel.Visibility = Visibility.Collapsed;

        foreach (ComboBoxItem item in StaffRoleCombo.Items)
        {
            if (item.Tag is string tag && tag.Equals(s.Role, StringComparison.OrdinalIgnoreCase))
            {
                StaffRoleCombo.SelectedItem = item;
                break;
            }
        }

        ResetStaffPwdBtn.Visibility = Visibility.Visible;
        ToggleStaffActiveBtn.Visibility = Visibility.Visible;
        ToggleStaffActiveBtn.Content = s.IsActive ? "Désactiver le compte" : "Réactiver le compte";
    }

    private string SelectedStaffRole()
        => StaffRoleCombo.SelectedItem is ComboBoxItem { Tag: string tag } ? tag : "Cashier";

    private async void OnSaveStaffClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(StaffFullNameBox.Text) || string.IsNullOrWhiteSpace(StaffEmailBox.Text)
            || (_selectedStaff is null && string.IsNullOrWhiteSpace(StaffUserNameBox.Text)))
        {
            DesktopUi.ShowToast("Champs requis", "Nom complet, identifiant (login) et e-mail sont obligatoires.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var role = SelectedStaffRole();
            if (_selectedStaff is null)
            {
                var input = new CreateStaffAccountInput(
                    StaffUserNameBox.Text.Trim(),
                    StaffFullNameBox.Text.Trim(),
                    StaffEmailBox.Text.Trim(),
                    StaffPhoneBox.Text.Trim(),
                    StaffWhatsAppBox.Text.Trim(),
                    StaffAddressBox.Text.Trim(),
                    role,
                    StaffCustomPasswordBox.Text.Trim());

                var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                    sp.GetRequiredService<DesktopAccountService>().CreateStaffAccountAsync(input));

                if (!res.IsSuccess || res.Value is null)
                {
                    DesktopUi.ShowToast("Création refusée", res.Error.Message, "error");
                    return;
                }

                ShowCredentialsCard(res.Value, isReset: false);
                DesktopUi.ShowToast("Compte créé & notifié", $"Identifiants envoyés à {res.Value.Account.FullName}.", "success");
                OnNewStaffClick(this, new RoutedEventArgs());
            }
            else
            {
                var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                    sp.GetRequiredService<DesktopAccountService>().UpdateStaffAccountAsync(
                        _selectedStaff.Id,
                        StaffFullNameBox.Text.Trim(),
                        StaffEmailBox.Text.Trim(),
                        StaffPhoneBox.Text.Trim(),
                        StaffWhatsAppBox.Text.Trim(),
                        StaffAddressBox.Text.Trim(),
                        role));

                if (!res.IsSuccess)
                {
                    DesktopUi.ShowToast("Modification refusée", res.Error.Message, "error");
                    return;
                }

                DesktopUi.ShowToast("Compte mis à jour", $"{res.Value!.FullName} ({res.Value.Role}) actualisé.", "success");
            }

            await RefreshAsync();
        }, "SaveStaffAccount", SaveStaffBtn);
    }

    private async void OnResetStaffPasswordClick(object sender, RoutedEventArgs e)
    {
        if (_selectedStaff is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DesktopAccountService>().ResetStaffPasswordAndNotifyAsync(_selectedStaff.Id));
            if (!res.IsSuccess || res.Value is null)
            {
                DesktopUi.ShowToast("Réinitialisation refusée", res.Error.Message, "error");
                return;
            }

            ShowCredentialsCard(res.Value, isReset: true);
            DesktopUi.ShowToast("Mot de passe réinitialisé", $"Nouveau mot de passe envoyé à {_selectedStaff.FullName}.", "success");
        }, "ResetStaffPassword", ResetStaffPwdBtn);
    }

    private async void OnToggleStaffActiveClick(object sender, RoutedEventArgs e)
    {
        if (_selectedStaff is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DesktopAccountService>().ToggleStaffActiveAsync(_selectedStaff.Id));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Action refusée", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Statut compte modifié", $"Le compte de {_selectedStaff.FullName} a été mis à jour.", "info");
            OnNewStaffClick(this, new RoutedEventArgs());
            await RefreshAsync();
        }, "ToggleStaffActive", ToggleStaffActiveBtn);
    }

    private void ShowCredentialsCard(CreatedStaffAccountResult result, bool isReset)
    {
        var channelsLabel = result.NotifiedChannels.Count > 0
            ? string.Join(", ", result.NotifiedChannels)
            : "Aucun canal configuré";

        StaffCredTitle.Text = isReset
            ? $"✓ Nouveau mot de passe envoyé ({channelsLabel})"
            : $"✓ Compte créé & notification envoyée ({channelsLabel})";

        _lastCredentialsClipboard =
            $"NyangoPress Desktop — Identifiants de connexion\n" +
            $"Nom : {result.Account.FullName}\n" +
            $"Rôle : {result.Account.Role}\n" +
            $"Login : {result.Account.UserName}\n" +
            $"E-mail : {result.Account.Email}\n" +
            $"Mot de passe temporaire : {result.TemporaryPassword}";

        StaffCredBody.Text =
            $"Login : {result.Account.UserName}  ·  E-mail : {result.Account.Email}\n" +
            $"Rôle : {result.Account.Role}  ·  Mot de passe : {result.TemporaryPassword}\n" +
            $"Notification transmise via : {channelsLabel} (consultable dans Notifications & Rappels).";
        StaffCredentialsCard.Visibility = Visibility.Visible;
    }

    private void OnCopyCredentialsClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastCredentialsClipboard)) return;
        System.Windows.Clipboard.SetText(_lastCredentialsClipboard);
        DesktopUi.ShowToast("Copié", "Les identifiants ont été copiés dans le presse-papiers.", "info");
    }

    private async void OnTestMySqlClick(object sender, RoutedEventArgs e)
    {
        await DesktopUi.RunSafeAsync(async () =>
        {
            var (ok, msg) = await MySqlDatabaseBootstrapper.TestConnectionAsync(MySqlConnBox.Text.Trim());
            DesktopUi.ShowToast(ok ? "MySQL 8.0 connecté" : "Test MySQL échoué", msg, ok ? "success" : "error");
        }, "TestMySql", TestMySqlBtn);
    }

    private async void OnBackupMySqlClick(object sender, RoutedEventArgs e)
    {
        var mysqldump = LocalMySqlSupervisor.FindMySqlBinary("mysqldump.exe");
        if (mysqldump is null)
        {
            DesktopUi.ShowToast("mysqldump introuvable", "Installez MySQL Server 8.0 sur ce poste pour sauvegarder en SQL.", "warning");
            return;
        }

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"nyangopress-backup-{DateTime.Now:yyyyMMdd-HHmm}.sql",
            DefaultExt = "sql",
            Filter = "Sauvegarde SQL (*.sql)|*.sql"
        };
        if (dlg.ShowDialog() != true) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var csb = new MySqlConnectionStringBuilder(MySqlConnBox.Text.Trim());
            var args = $"--host={csb.Server} --port={(csb.Port == 0 ? 3306 : csb.Port)} --user={csb.UserID} \"--password={csb.Password}\" --databases {csb.Database}";
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = mysqldump,
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return;

            var sql = await proc.StandardOutput.ReadToEndAsync();
            var err = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            if (proc.ExitCode != 0)
            {
                DesktopUi.ShowToast("Échec sauvegarde", err, "error");
                return;
            }

            await File.WriteAllTextAsync(dlg.FileName, sql);
            DesktopUi.ShowToast("Sauvegarde SQL réussie", $"Base exportée vers {Path.GetFileName(dlg.FileName)}.", "success");
        }, "BackupMySql", BackupMySqlBtn);
    }

    private async void OnSaveSettingsClick(object sender, RoutedEventArgs e)
    {
        await DesktopUi.RunSafeAsync(async () =>
        {
            var smtpPort = int.TryParse(SmtpPortBox.Text.Trim(), out var p) && p > 0 ? p : 587;
            var updated = DesktopSettingsStore.Load() with
            {
                StationName = string.IsNullOrWhiteSpace(StationNameBox.Text) ? "Poste Comptoir" : StationNameBox.Text.Trim(),
                MySqlConnectionString = MySqlConnBox.Text.Trim(),
                AutoStartLocalMySql = AutoStartMySqlCheck.IsChecked == true,
                DarkTheme = DarkThemeCheck.IsChecked == true,
                MinimizeToTrayOnClose = TrayCheck.IsChecked == true,
                SmtpHost = SmtpHostBox.Text.Trim(),
                SmtpPort = smtpPort,
                SmtpUsername = SmtpUserBox.Text.Trim(),
                SmtpPassword = SmtpPassBox.Password,
                SmtpUseStartTls = SmtpTlsCheck.IsChecked == true,
                WhatsAppPhoneNumberId = WaPhoneIdBox.Text.Trim(),
                WhatsAppAccessToken = WaTokenBox.Password,
                SmsUsername = SmsUserBox.Text.Trim(),
                SmsApiKey = SmsKeyBox.Password
            };

            var (ok, status) = await App.RebuildHostAsync(updated);
            if (!ok)
            {
                DesktopUi.ShowToast("Reconnexion MySQL échouée", status, "error");
                return;
            }

            DesktopUi.ShowToast("Paramètres appliqués", $"{status} — Configuration enregistrée.", "success");
        }, "SaveDesktopSettings", SaveSettingsBtn);
    }
}
