using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using MySql.Data.MySqlClient;

namespace NyangoPress.Setup;

public sealed record InstallOptions
{
    public string Language { get; init; } = "fr";
    public string InstallDir { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyangoPress");
    public bool IncludeLocalServer { get; init; } = true;
    public bool CreateDesktopShortcut { get; init; } = true;
    public bool CreateStartMenuShortcut { get; init; } = true;
    public string StationName { get; init; } = "Poste Comptoir Principal";
    public string ApiBaseUrl { get; init; } = "http://localhost:5059";
    public string MySqlConnectionString { get; init; } = "Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;";
    public string SmtpHost { get; init; } = "localhost";
    public int SmtpPort { get; init; } = 1025;
    public string SmtpFromAddress { get; init; } = "no-reply@nyangopress.local";
    public bool MirrorNotificationsToMailpit { get; init; } = true;
}

public static class InstallerEngine
{
    private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NyangoPress";
    private const string EmbeddedPayloadResource = "NyangoPress.Setup.payload.zip";

    public static async Task<(bool Ok, string Detail)> TestMySqlAsync(string connectionString, CancellationToken ct = default)
    {
        try
        {
            var csb = new MySqlConnectionStringBuilder(connectionString);
            var targetDb = csb.Database;
            csb.Database = string.Empty;

            await using var conn = new MySqlConnection(csb.ConnectionString);
            await conn.OpenAsync(ct);

            if (!string.IsNullOrWhiteSpace(targetDb))
            {
                await using var createCmd = conn.CreateCommand();
                createCmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{targetDb.Replace("`", string.Empty)}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                await createCmd.ExecuteNonQueryAsync(ct);
            }

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT VERSION();";
            var ver = (await cmd.ExecuteScalarAsync(ct))?.ToString() ?? "MySQL 8";
            return (true, $"MySQL {ver} (base `{targetDb}` prête)");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static string? GetExistingInstallLocation()
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallRegPath);
        return key?.GetValue("InstallLocation") as string;
    }

    public static async Task<string> InstallAsync(
        InstallOptions opts,
        IProgress<(int Percent, string Message)> progress,
        CancellationToken ct = default)
    {
        var fr = opts.Language == "fr";
        progress.Report((5, fr ? "Arrêt des instances actives de NyangoPress..." : "Stopping running NyangoPress instances..."));
        KillProcesses("NyangoPress.Desktop", "NyangoPress.Api");
        await Task.Delay(350, ct);

        Directory.CreateDirectory(opts.InstallDir);
        var desktopDir = Path.Combine(opts.InstallDir, "Desktop");
        var apiDir = Path.Combine(opts.InstallDir, "Api");

        progress.Report((20, fr ? "Extraction et déploiement des composants Desktop..." : "Extracting and deploying Desktop components..."));
        var deployedFromPayload = await TryDeployPayloadZipAsync(opts.InstallDir, opts.IncludeLocalServer, ct);

        if (!deployedFromPayload)
        {
            progress.Report((32, fr ? "Copie depuis les binaires locaux compilés..." : "Copying from locally built binaries..."));
            DeployFromLocalDirectories(desktopDir, apiDir, opts.IncludeLocalServer);
        }

        progress.Report((60, fr ? "Génération de la configuration du poste et de l'API..." : "Writing workstation & API configuration..."));
        await WriteConfigsAsync(desktopDir, apiDir, opts, ct);

        progress.Report((75, fr ? "Installation de l'icône et du désinstallateur Windows..." : "Installing application icon and Windows uninstaller..."));
        var currentExe = Environment.ProcessPath;
        var uninstallExe = Path.Combine(opts.InstallDir, "NyangoPress.Uninstall.exe");
        if (!string.IsNullOrWhiteSpace(currentExe) && File.Exists(currentExe))
        {
            try
            {
                if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(currentExe, uninstallExe, overwrite: true);
                }
            }
            catch (IOException ex)
            {
                Trace.WriteLine($"Copie désinstallateur ignorée : {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.WriteLine($"Copie désinstallateur refusée : {ex.Message}");
            }
        }

        var desktopExe = Path.Combine(desktopDir, "NyangoPress.Desktop.exe");
        var iconPath = Path.Combine(desktopDir, "Assets", "app.ico");
        if (!File.Exists(iconPath)) iconPath = desktopExe;

        progress.Report((88, fr ? "Création des raccourcis Bureau et Menu Démarrer..." : "Creating Desktop & Start Menu shortcuts..."));
        if (opts.CreateDesktopShortcut)
        {
            var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NyangoPress Desktop.lnk");
            CreateShortcut(lnk, desktopExe, string.Empty, desktopDir, iconPath, "NyangoPress — Suite Desktop Pressing");
        }

        if (opts.CreateStartMenuShortcut)
        {
            var startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "NyangoPress");
            Directory.CreateDirectory(startDir);
            CreateShortcut(Path.Combine(startDir, "NyangoPress Desktop.lnk"), desktopExe, string.Empty, desktopDir, iconPath, "NyangoPress — Suite Desktop Pressing");
            if (File.Exists(uninstallExe))
            {
                CreateShortcut(Path.Combine(startDir, "Désinstaller NyangoPress.lnk"), uninstallExe, "--uninstall", opts.InstallDir, iconPath, "Désinstaller NyangoPress Desktop");
            }
        }

        progress.Report((95, fr ? "Enregistrement dans Applications Windows..." : "Registering in Windows Installed Apps..."));
        RegisterUninstallEntry(opts.InstallDir, desktopExe, uninstallExe, iconPath);

        progress.Report((100, fr ? "Installation terminée avec succès !" : "Installation completed successfully!"));
        return desktopExe;
    }

    public static void Uninstall(string? installDir, Action<string>? log = null)
    {
        installDir ??= GetExistingInstallLocation()
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NyangoPress");

        log?.Invoke("Arrêt des processus NyangoPress...");
        KillProcesses("NyangoPress.Desktop", "NyangoPress.Api");

        var desktopShortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NyangoPress Desktop.lnk");
        if (File.Exists(desktopShortcut)) File.Delete(desktopShortcut);

        var startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "NyangoPress");
        if (Directory.Exists(startDir)) Directory.Delete(startDir, recursive: true);

        Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, throwOnMissingSubKey: false);

        if (Directory.Exists(installDir))
        {
            log?.Invoke($"Suppression de {installDir}...");
            var currentExe = Environment.ProcessPath ?? string.Empty;
            var insideInstallDir = !string.IsNullOrEmpty(currentExe)
                && Path.GetFullPath(currentExe).StartsWith(Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase);

            if (insideInstallDir)
            {
                // Suppression différée du répertoire après sortie du désinstallateur
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c choice /c Y /n /d Y /t 2 > nul & rmdir /s /q \"{installDir}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            else
            {
                Directory.Delete(installDir, recursive: true);
            }
        }
        log?.Invoke("NyangoPress Desktop désinstallé proprement.");
    }

    private static async Task<bool> TryDeployPayloadZipAsync(string installDir, bool includeLocalServer, CancellationToken ct)
    {
        var asm = Assembly.GetExecutingAssembly();
        await using var embedded = asm.GetManifestResourceStream(EmbeddedPayloadResource);
        Stream? zipStream = embedded;

        var adjacentZip = Path.Combine(AppContext.BaseDirectory, "payload.zip");
        if (zipStream is null && File.Exists(adjacentZip))
        {
            zipStream = File.OpenRead(adjacentZip);
        }

        if (zipStream is null)
        {
            var adjacentPayloadDir = Path.Combine(AppContext.BaseDirectory, "payload");
            if (Directory.Exists(Path.Combine(adjacentPayloadDir, "Desktop")))
            {
                CopyDirectory(Path.Combine(adjacentPayloadDir, "Desktop"), Path.Combine(installDir, "Desktop"));
                if (includeLocalServer && Directory.Exists(Path.Combine(adjacentPayloadDir, "Api")))
                {
                    CopyDirectory(Path.Combine(adjacentPayloadDir, "Api"), Path.Combine(installDir, "Api"));
                }
                return true;
            }
            return false;
        }

        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var normalized = entry.FullName.Replace('/', '\\');
            if (!includeLocalServer && normalized.StartsWith("Api\\", StringComparison.OrdinalIgnoreCase))
                continue;

            var destPath = Path.GetFullPath(Path.Combine(installDir, normalized));
            if (!destPath.StartsWith(Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase))
                continue;

            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            await using var entryStream = entry.Open();
            await using var fs = File.Create(destPath);
            await entryStream.CopyToAsync(fs, ct);
        }

        return File.Exists(Path.Combine(installDir, "Desktop", "NyangoPress.Desktop.exe"));
    }

    private static void DeployFromLocalDirectories(string desktopDir, string apiDir, bool includeLocalServer)
    {
        var repoRoot = FindSolutionRoot(AppContext.BaseDirectory)
            ?? throw new DirectoryNotFoundException("Aucun package payload.zip embarqué ni compilation locale trouvée. Exécutez installer/build-setup.ps1.");

        var deskSrc = PickBuildFolder(Path.Combine(repoRoot, "src", "NyangoPress.Desktop", "bin"));
        if (deskSrc is null)
            throw new DirectoryNotFoundException("NyangoPress.Desktop n'est pas encore compilé.");
        CopyDirectory(deskSrc, desktopDir);

        if (includeLocalServer)
        {
            var apiSrc = PickBuildFolder(Path.Combine(repoRoot, "src", "NyangoPress.Api", "bin"));
            if (apiSrc is not null) CopyDirectory(apiSrc, apiDir);
        }
    }

    private static string? PickBuildFolder(string binRoot)
    {
        var candidates = new[]
        {
            Path.Combine(binRoot, "Release", "net10.0-windows10.0.19041.0"),
            Path.Combine(binRoot, "Debug", "net10.0-windows10.0.19041.0"),
            Path.Combine(binRoot, "Release", "net10.0-windows"),
            Path.Combine(binRoot, "Debug", "net10.0-windows"),
            Path.Combine(binRoot, "Release", "net10.0"),
            Path.Combine(binRoot, "Debug", "net10.0")
        };
        return candidates.FirstOrDefault(Directory.Exists);
    }

    private static async Task WriteConfigsAsync(string desktopDir, string apiDir, InstallOptions opts, CancellationToken ct)
    {
        Directory.CreateDirectory(desktopDir);
        var stationJson = JsonSerializer.Serialize(new
        {
            stationName = opts.StationName,
            stationRoleHint = opts.IncludeLocalServer ? "Poste Principal & Caisse" : "Poste Client LAN",
            apiBaseUrl = opts.ApiBaseUrl.TrimEnd('/'),
            autoStartLocalApi = opts.IncludeLocalServer,
            minimizeToTrayOnClose = false,
            enableDesktopNotifications = true,
            enableSoundAlerts = true,
            thermalPrinterName = "Imprimante 80mm par défaut"
        }, new JsonSerializerOptions { WriteIndented = true });

        await File.WriteAllTextAsync(Path.Combine(desktopDir, "desktop-config.json"), stationJson, Encoding.UTF8, ct);

        // Écrire aussi dans %LocalAppData%\NyangoPress\desktop-config.json
        var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NyangoPress");
        Directory.CreateDirectory(appDataDir);
        await File.WriteAllTextAsync(Path.Combine(appDataDir, "desktop-config.json"), stationJson, Encoding.UTF8, ct);

        if (opts.IncludeLocalServer && Directory.Exists(apiDir))
        {
            var generatedJwtKey = RandomNumberGenerator.GetHexString(64);
            var apiConfig = JsonSerializer.Serialize(new
            {
                ConnectionStrings = new { Default = opts.MySqlConnectionString },
                Jwt = new { Key = generatedJwtKey },
                Database = new { AutoMigrate = true },
                Smtp = new
                {
                    Host = opts.SmtpHost,
                    Port = opts.SmtpPort,
                    Security = "None",
                    FromAddress = opts.SmtpFromAddress,
                    FromName = "NyangoPress"
                },
                Notifications = new
                {
                    UseFake = false,
                    MirrorToMailpitWhenUnconfigured = opts.MirrorNotificationsToMailpit,
                    ConnectionStringName = "Default"
                }
            }, new JsonSerializerOptions { WriteIndented = true });

            await File.WriteAllTextAsync(Path.Combine(apiDir, "appsettings.Production.json"), apiConfig, Encoding.UTF8, ct);
            await File.WriteAllTextAsync(Path.Combine(apiDir, "appsettings.Development.json"), apiConfig, Encoding.UTF8, ct);
        }
    }

    private static void RegisterUninstallEntry(string installDir, string desktopExe, string uninstallExe, string iconPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallRegPath);
        key.SetValue("DisplayName", "NyangoPress Desktop");
        key.SetValue("DisplayVersion", "1.0.0");
        key.SetValue("Publisher", "NyangoPress");
        key.SetValue("InstallLocation", installDir);
        key.SetValue("DisplayIcon", File.Exists(iconPath) ? iconPath : desktopExe);
        key.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void CreateShortcut(string lnkPath, string targetExe, string args, string workingDir, string iconPath, string desc)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(lnkPath);
        shortcut.TargetPath = targetExe;
        shortcut.Arguments = args;
        shortcut.WorkingDirectory = workingDir;
        shortcut.IconLocation = iconPath;
        shortcut.Description = desc;
        shortcut.Save();
    }

    private static void CopyDirectory(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var subDir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectory(subDir, Path.Combine(destinationDir, Path.GetFileName(subDir)));
        }
    }

    private static void KillProcesses(params string[] names)
    {
        foreach (var n in names)
        {
            foreach (var p in Process.GetProcessesByName(n))
            {
                try
                {
                    p.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException ex)
                {
                    Trace.WriteLine($"Processus {n} déjà terminé : {ex.Message}");
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    Trace.WriteLine($"Impossible d'arrêter {n} : {ex.Message}");
                }
            }
        }
    }

    private static string? FindSolutionRoot(string startDir)
    {
        var dir = new DirectoryInfo(startDir);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "NyangoPress.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }
}
