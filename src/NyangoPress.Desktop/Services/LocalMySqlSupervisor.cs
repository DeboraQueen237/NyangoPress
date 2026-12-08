using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using MySql.Data.MySqlClient;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Supervise la base de données MySQL 8.0 locale partagée (sans Docker, sans serveur Web).
/// Si le poste cible localhost:3306 et qu'aucun service MySQL n'écoute encore, démarre automatiquement
/// une instance locale partagée accessible par tous les postes du réseau local du pressing.
/// </summary>
public sealed class LocalMySqlSupervisor : IDisposable
{
    private Process? _startedMysqlProcess;

    public string LastStatusMessage { get; private set; } = "Initialisation MySQL 8.0...";

    public async Task<bool> EnsureMySqlReachableAsync(string connectionString, bool autoStartLocal, CancellationToken ct = default)
    {
        var (host, port) = ParseEndpoint(connectionString);
        var isLocal = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host == "127.0.0.1"
            || host == "::1";

        var probeHost = isLocal ? "127.0.0.1" : host;
        if (await IsTcpPortOpenAsync(probeHost, port, ct) || (isLocal && await IsTcpPortOpenAsync("localhost", port, ct)))
        {
            LastStatusMessage = $"MySQL 8.0 connecté ({probeHost}:{port})";
            DesktopDiagnostics.LogInfo("MySQL", LastStatusMessage);
            return true;
        }

        if (!autoStartLocal || !isLocal)
        {
            LastStatusMessage = $"Serveur MySQL partagé inaccessible ({host}:{port})";
            return false;
        }

        var mysqld = FindMySqlBinary("mysqld.exe");
        if (mysqld is null)
        {
            LastStatusMessage = "MySQL 8.0 introuvable sur ce PC (installez MySQL Server 8.0 ou indiquez l'IP du poste serveur)";
            return false;
        }

        var dataDir = Path.Combine(DesktopSettingsStore.AppDataRoot, "mysql-data");
        Directory.CreateDirectory(dataDir);

        var initSqlPath = Path.Combine(DesktopSettingsStore.AppDataRoot, "mysql-init.sql");
        var csb = new MySqlConnectionStringBuilder(connectionString);
        var dbName = string.IsNullOrWhiteSpace(csb.Database) ? "nyangopress" : csb.Database.Replace("`", string.Empty);
        var uid = string.IsNullOrWhiteSpace(csb.UserID) ? "nyango" : csb.UserID.Replace("'", string.Empty);
        var pwd = (csb.Password ?? "NyangoPress2026!").Replace("'", string.Empty);

        var initSql = $"""
            CREATE DATABASE IF NOT EXISTS `{dbName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            CREATE USER IF NOT EXISTS '{uid}'@'localhost' IDENTIFIED BY '{pwd}';
            CREATE USER IF NOT EXISTS '{uid}'@'%' IDENTIFIED BY '{pwd}';
            ALTER USER '{uid}'@'localhost' IDENTIFIED BY '{pwd}';
            ALTER USER '{uid}'@'%' IDENTIFIED BY '{pwd}';
            GRANT ALL PRIVILEGES ON `{dbName}`.* TO '{uid}'@'localhost';
            GRANT ALL PRIVILEGES ON `{dbName}`.* TO '{uid}'@'%';
            FLUSH PRIVILEGES;
            """;
        await File.WriteAllTextAsync(initSqlPath, initSql, new UTF8Encoding(false), ct);

        if (!Directory.Exists(Path.Combine(dataDir, "mysql")))
        {
            LastStatusMessage = "Première initialisation de la base MySQL 8.0 locale partagée...";
            DesktopDiagnostics.LogInfo("MySQL", $"Initialisation du dossier de données : {dataDir}");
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

        LastStatusMessage = $"Démarrage du serveur MySQL 8.0 local partagé (port {port})...";
        DesktopDiagnostics.LogInfo("MySQL", $"Lancement de mysqld.exe sur 0.0.0.0:{port}");
        _startedMysqlProcess = Process.Start(new ProcessStartInfo
        {
            FileName = mysqld,
            Arguments = $"--datadir=\"{dataDir}\" --port={port} --bind-address=0.0.0.0 --init-file=\"{initSqlPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        for (var i = 0; i < 40 && !ct.IsCancellationRequested; i++)
        {
            await Task.Delay(400, ct);
            if (await IsTcpPortOpenAsync("127.0.0.1", port, ct))
            {
                LastStatusMessage = $"MySQL 8.0 local partagé prêt (0.0.0.0:{port})";
                return true;
            }
        }

        LastStatusMessage = $"Délai d'attente MySQL 8.0 dépassé sur le port {port}";
        return false;
    }

    public static string? FindMySqlBinary(string exeName)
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

    private static (string Host, int Port) ParseEndpoint(string connectionString)
    {
        try
        {
            var csb = new MySqlConnectionStringBuilder(connectionString);
            return (string.IsNullOrWhiteSpace(csb.Server) ? "localhost" : csb.Server, csb.Port == 0 ? 3306 : (int)csb.Port);
        }
        catch (ArgumentException)
        {
            return ("localhost", 3306);
        }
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

    public void Dispose()
    {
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
    }
}
