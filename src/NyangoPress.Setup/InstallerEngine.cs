using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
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
    public bool AutoStartLocalMySql { get; init; } = true;
    public bool DarkTheme { get; init; }
    public bool CreateDesktopShortcut { get; init; } = true;
    public bool CreateStartMenuShortcut { get; init; } = true;
    public string StationName { get; init; } = "Poste Comptoir Principal";
    public string MySqlConnectionString { get; init; } =
        "Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;";
    public string SmtpHost { get; init; } = "localhost";
    public int SmtpPort { get; init; } = 587;
    public string SmtpFromAddress { get; init; } = "no-reply@nyangopress.cm";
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
        progress.Report((5, fr ? "Arrêt des instances actives de NyangoPress Desktop..." : "Stopping running NyangoPress Desktop instances..."));
        KillProcesses("NyangoPress.Desktop");
        await Task.Delay(350, ct);

        Directory.CreateDirectory(opts.InstallDir);
        var desktopDir = Path.Combine(opts.InstallDir, "Desktop");

        // Nettoyer d'éventuels anciens dossiers hérités d'une ancienne installation
        var legacyApiDir = Path.Combine(opts.InstallDir, "Api");
        if (Directory.Exists(legacyApiDir))
        {
            try
            {
                Directory.Delete(legacyApiDir, recursive: true);
            }
            catch (IOException ex)
            {
                Trace.WriteLine($"Nettoyage ancien dossier ignoré : {ex.Message}");
            }
        }

        progress.Report((22, fr ? "Extraction et déploiement de NyangoPress Desktop (100 % natif)..." : "Extracting and deploying pure native NyangoPress Desktop..."));
        var deployedFromPayload = await TryDeployPayloadZipAsync(opts.InstallDir, ct);

        if (!deployedFromPayload)
        {
            progress.Report((35, fr ? "Copie depuis les binaires locaux compilés..." : "Copying from locally built binaries..."));
            DeployFromLocalDirectory(desktopDir);
        }

        progress.Report((62, fr ? "Génération de la configuration MySQL 8.0 & Poste Desktop..." : "Writing MySQL 8.0 & Desktop station configuration..."));
        await WriteConfigsAsync(desktopDir, opts, ct);

        progress.Report((76, fr ? "Installation de l'icône et du désinstallateur Windows..." : "Installing application icon and Windows uninstaller..."));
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
            CreateShortcut(lnk, desktopExe, string.Empty, desktopDir, iconPath, "NyangoPress — Logiciel Pressing 100 % Desktop");
        }

        if (opts.CreateStartMenuShortcut)
        {
            var startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "NyangoPress");
            Directory.CreateDirectory(startDir);
            CreateShortcut(Path.Combine(startDir, "NyangoPress Desktop.lnk"), desktopExe, string.Empty, desktopDir, iconPath, "NyangoPress — Logiciel Pressing 100 % Desktop");
            if (File.Exists(uninstallExe))
            {
                CreateShortcut(Path.Combine(startDir, "Désinstaller NyangoPress.lnk"), uninstallExe, "--uninstall", opts.InstallDir, iconPath, "Désinstaller NyangoPress Desktop");
            }
        }

        progress.Report((96, fr ? "Enregistrement dans Applications Windows..." : "Registering in Windows Installed Apps..."));
        RegisterUninstallEntry(opts.InstallDir, desktopExe, uninstallExe, iconPath);

        progress.Report((100, fr ? "Installation terminée avec succès !" : "Installation completed successfully!"));
        return desktopExe;
    }

    public static void Uninstall(string? installDir, Action<string>? log = null)
    {
        installDir ??= GetExistingInstallLocation()
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NyangoPress");

        log?.Invoke("Arrêt de NyangoPress Desktop...");
        KillProcesses("NyangoPress.Desktop");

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

    private static async Task<bool> TryDeployPayloadZipAsync(string installDir, CancellationToken ct)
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
            var adjacentPayloadDir = Path.Combine(AppContext.BaseDirectory, "payload", "Desktop");
            if (Directory.Exists(adjacentPayloadDir))
            {
                CopyDirectory(adjacentPayloadDir, Path.Combine(installDir, "Desktop"));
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

    private static void DeployFromLocalDirectory(string desktopDir)
    {
        var repoRoot = FindSolutionRoot(AppContext.BaseDirectory)
            ?? throw new DirectoryNotFoundException("Aucun package payload.zip embarqué ni compilation locale trouvée. Exécutez installer/build-setup.ps1.");

        var deskSrc = PickBuildFolder(Path.Combine(repoRoot, "src", "NyangoPress.Desktop", "bin"));
        if (deskSrc is null)
            throw new DirectoryNotFoundException("NyangoPress.Desktop n'est pas encore compilé.");
        CopyDirectory(deskSrc, desktopDir);
    }

    private static string? PickBuildFolder(string binRoot)
    {
        var candidates = new[]
        {
            Path.Combine(binRoot, "Release", "net10.0-windows"),
            Path.Combine(binRoot, "Debug", "net10.0-windows")
        };
        return candidates.FirstOrDefault(Directory.Exists);
    }

    private static async Task WriteConfigsAsync(string desktopDir, InstallOptions opts, CancellationToken ct)
    {
        Directory.CreateDirectory(desktopDir);
        var settingsJson = JsonSerializer.Serialize(new
        {
            stationName = opts.StationName,
            mySqlConnectionString = opts.MySqlConnectionString,
            autoStartLocalMySql = opts.AutoStartLocalMySql,
            darkTheme = opts.DarkTheme,
            language = opts.Language,
            minimizeToTrayOnClose = false,
            enableDesktopNotifications = true,
            thermalPrinterName = "Imprimante 80mm par défaut",
            smtpHost = opts.SmtpHost,
            smtpPort = opts.SmtpPort,
            smtpUsername = string.Empty,
            smtpPassword = string.Empty,
            smtpFromAddress = opts.SmtpFromAddress,
            smtpUseStartTls = opts.SmtpPort == 587
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });

        var utf8NoBom = new UTF8Encoding(false);
        await File.WriteAllTextAsync(Path.Combine(desktopDir, "desktop-settings.json"), settingsJson, utf8NoBom, ct);

        var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NyangoPress");
        Directory.CreateDirectory(appDataDir);
        await File.WriteAllTextAsync(Path.Combine(appDataDir, "desktop-settings.json"), settingsJson, utf8NoBom, ct);
    }

    private static void RegisterUninstallEntry(string installDir, string desktopExe, string uninstallExe, string iconPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallRegPath);
        key.SetValue("DisplayName", "NyangoPress Desktop");
        key.SetValue("DisplayVersion", "2.0.0");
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
