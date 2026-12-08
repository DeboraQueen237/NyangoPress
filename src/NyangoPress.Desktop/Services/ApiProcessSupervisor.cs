using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Supervise la base MySQL 8.0 locale partagée (sans Docker) et le serveur local NyangoPress.Api
/// lorsque l'application Desktop fonctionne en poste autonome / principal.
/// </summary>
public sealed class ApiProcessSupervisor : IDisposable
{
    private Process? _startedMysqlProcess;
    private Process? _startedApiProcess;
    private readonly HttpClient _probe = new() { Timeout = TimeSpan.FromSeconds(2) };

    public string LastStatusMessage { get; private set; } = "Initialisation...";

    public async Task<bool> EnsureApiRunningAsync(string baseUrl, bool autoStart, CancellationToken ct = default)
    {
        if (await IsHealthyAsync(baseUrl, ct))
        {
            LastStatusMessage = $"Serveur API connecté ({baseUrl})";
            return true;
        }

        if (!autoStart || !IsLoopbackUrl(baseUrl))
        {
            LastStatusMessage = $"Serveur distant configuré ({baseUrl})";
            return false;
        }

        // 1. S'assurer qu'un serveur MySQL 8.0 local partagé écoute sur le port 3306 (sans Docker)
        await EnsureLocalMySqlRunningAsync(ct);

        // 2. Démarrer le serveur local NyangoPress.Api
        var started = TryStartLocalApiProcess(baseUrl);
        if (!started)
        {
            LastStatusMessage = "Exécutable API local introuvable — lancement manuel requis";
            return false;
        }

        LastStatusMessage = "Démarrage du moteur NyangoPress.Api & MySQL partagé...";
        for (var i = 0; i < 45 && !ct.IsCancellationRequested; i++)
        {
            await Task.Delay(500, ct);
            if (await IsHealthyAsync(baseUrl, ct))
            {
                LastStatusMessage = $"Serveur API & MySQL prêts ({baseUrl})";
                return true;
            }
        }

        LastStatusMessage = "Délai d'attente API dépassé (vérifiez MySQL sur le port 3306)";
        return false;
    }

    public async Task<bool> IsHealthyAsync(string baseUrl, CancellationToken ct = default)
    {
        try
        {
            var url = baseUrl.TrimEnd('/') + "/health/ready";
            using var resp = await _probe.GetAsync(url, ct);
            return resp.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            DesktopDiagnostics.LogInfo("ApiHealthProbe", $"API pas encore joignable ({baseUrl}) : {ex.Message}");
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    private async Task EnsureLocalMySqlRunningAsync(CancellationToken ct)
    {
        if (await IsTcpPortOpenAsync("127.0.0.1", 3306, ct))
            return;

        var mysqld = FindMySqlBinary("mysqld.exe");
        if (mysqld is null)
            return;

        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NyangoPress",
            "mysql-data");
        Directory.CreateDirectory(dataDir);

        var initSqlPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NyangoPress",
            "init-nyangopress.sql");

        var initSql = """
            CREATE DATABASE IF NOT EXISTS `nyangopress` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            CREATE USER IF NOT EXISTS 'nyango'@'localhost' IDENTIFIED BY 'NyangoPress2026!';
            CREATE USER IF NOT EXISTS 'nyango'@'%' IDENTIFIED BY 'NyangoPress2026!';
            GRANT ALL PRIVILEGES ON `nyangopress`.* TO 'nyango'@'localhost';
            GRANT ALL PRIVILEGES ON `nyangopress`.* TO 'nyango'@'%';
            FLUSH PRIVILEGES;
            """;
        await File.WriteAllTextAsync(initSqlPath, initSql, new UTF8Encoding(false), ct);

        if (!Directory.Exists(Path.Combine(dataDir, "mysql")))
        {
            LastStatusMessage = "Initialisation de la base MySQL locale partagée...";
            var initProc = Process.Start(new ProcessStartInfo
            {
                FileName = mysqld,
                Arguments = $"--initialize-insecure --datadir=\"{dataDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (initProc is not null)
                await initProc.WaitForExitAsync(ct);
        }

        LastStatusMessage = "Démarrage du serveur MySQL local partagé (port 3306)...";
        _startedMysqlProcess = Process.Start(new ProcessStartInfo
        {
            FileName = mysqld,
            Arguments = $"--datadir=\"{dataDir}\" --port=3306 --bind-address=0.0.0.0 --init-file=\"{initSqlPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        for (var i = 0; i < 30 && !ct.IsCancellationRequested; i++)
        {
            await Task.Delay(500, ct);
            if (await IsTcpPortOpenAsync("127.0.0.1", 3306, ct))
                return;
        }
    }

    private static string? FindMySqlBinary(string exeName)
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MySQL", "MySQL Server 8.0", "bin", exeName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MySQL", "MySQL Server 8.4", "bin", exeName),
            @"C:\xampp\mysql\bin\" + exeName,
            @"C:\wamp64\bin\mysql\mysql8.0.31\bin\" + exeName
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static async Task<bool> IsTcpPortOpenAsync(string host, int port, CancellationToken ct)
    {
        try
        {
            using var tcp = new TcpClient();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(600);
            await tcp.ConnectAsync(host, port, linked.Token);
            return tcp.Connected;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private bool TryStartLocalApiProcess(string baseUrl)
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "api", "NyangoPress.Api.exe"),
            Path.Combine(baseDir, "..", "api", "NyangoPress.Api.exe"),
            Path.Combine(baseDir, "NyangoPress.Api.exe")
        };

        foreach (var exe in candidates)
        {
            var full = Path.GetFullPath(exe);
            if (File.Exists(full))
            {
                return LaunchProcess(full, $"--urls \"{baseUrl.TrimEnd('/')}\"", Path.GetDirectoryName(full)!);
            }
        }

        var slnRoot = FindSolutionRoot(baseDir);
        if (slnRoot is not null)
        {
            var releaseExe = Path.Combine(slnRoot, "src", "NyangoPress.Api", "bin", "Release", "net10.0", "NyangoPress.Api.exe");
            var debugExe = Path.Combine(slnRoot, "src", "NyangoPress.Api", "bin", "Debug", "net10.0", "NyangoPress.Api.exe");
            var exePath = File.Exists(debugExe) ? debugExe : (File.Exists(releaseExe) ? releaseExe : null);
            var apiDir = Path.Combine(slnRoot, "src", "NyangoPress.Api");
            if (exePath is not null)
            {
                return LaunchProcess(exePath, $"--urls \"{baseUrl.TrimEnd('/')}\" --environment Development", apiDir);
            }

            return LaunchProcess("dotnet", $"run --project \"{apiDir}\" --no-build --launch-profile http", slnRoot);
        }

        return false;
    }

    private bool LaunchProcess(string fileName, string args, string workingDir)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            _startedApiProcess = Process.Start(psi);
            return _startedApiProcess is not null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DesktopDiagnostics.LogError("LaunchApiProcess", ex);
            return false;
        }
        catch (InvalidOperationException ex)
        {
            DesktopDiagnostics.LogError("LaunchApiProcess", ex);
            return false;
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

    private static bool IsLoopbackUrl(string baseUrl)
        => Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && uri.IsLoopback;

    public void Dispose()
    {
        try
        {
            if (_startedApiProcess is { HasExited: false })
            {
                _startedApiProcess.Kill(entireProcessTree: true);
                _startedApiProcess.Dispose();
            }
        }
        catch (InvalidOperationException ex)
        {
            DesktopDiagnostics.LogError("DisposeApiProcess", ex);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DesktopDiagnostics.LogError("DisposeApiProcess", ex);
        }
        try
        {
            if (_startedMysqlProcess is { HasExited: false })
            {
                _startedMysqlProcess.Kill(entireProcessTree: true);
                _startedMysqlProcess.Dispose();
            }
        }
        catch (InvalidOperationException ex)
        {
            DesktopDiagnostics.LogError("DisposeMySqlProcess", ex);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DesktopDiagnostics.LogError("DisposeMySqlProcess", ex);
        }
        _probe.Dispose();
    }
}
