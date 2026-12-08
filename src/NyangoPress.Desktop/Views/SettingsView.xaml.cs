using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using MySql.Data.MySqlClient;
using NyangoPress.Application.Audit;
using NyangoPress.Desktop.Services;
using NyangoPress.Domain.Identity;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Desktop.Views;

public partial class SettingsView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record StaffRowVm(string FullName, string UserName, string Email, string Role, bool IsActive);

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

        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            var auditSvc = sp.GetRequiredService<AuditQueryService>();

            var staff = await (
                from u in db.Set<AppUser>().AsNoTracking()
                join ur in db.Set<IdentityUserRole<Guid>>() on u.Id equals ur.UserId
                join r in db.Set<AppRole>() on ur.RoleId equals r.Id
                orderby u.FullName
                select new StaffRowVm(u.FullName, u.UserName ?? "", u.Email ?? "", r.Name ?? "", u.IsActive))
                .ToListAsync();

            var auditPage = await auditSvc.ListAsync(new AuditQuery(Page: 1, PageSize: 80), CancellationToken.None);
            return (staff, auditPage.Items);
        });

        StaffGrid.ItemsSource = data.staff;
        AuditGrid.ItemsSource = data.Items;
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
