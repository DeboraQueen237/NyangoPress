using System.Diagnostics;
using System.IO;
using System.Text;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Journalisation locale des événements et erreurs de l'application Desktop
/// dans %LocalAppData%\NyangoPress\logs\desktop.log afin qu'aucune panne ne soit silencieuse.
/// </summary>
public static class DesktopDiagnostics
{
    private static readonly Lock SyncRoot = new();

    public static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyangoPress",
        "logs");

    public static string LogFilePath => Path.Combine(LogDirectory, "desktop.log");

    public static void LogInfo(string context, string message)
        => WriteEntry("INFO", context, message, null);

    public static void LogError(string context, Exception ex)
        => WriteEntry("ERROR", context, ex.Message, ex);

    private static void WriteEntry(string level, string context, string message, Exception? ex)
    {
        var sb = new StringBuilder();
        sb.Append('[').Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ")
          .Append(level).Append(" [").Append(context).Append("] ").AppendLine(message);

        if (ex is not null)
        {
            sb.AppendLine(ex.ToString());
        }

        var line = sb.ToString();
        Trace.WriteLine(line);

        lock (SyncRoot)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(LogFilePath, line, Encoding.UTF8);
            }
            catch (IOException ioEx)
            {
                Trace.WriteLine($"Impossible d'écrire dans {LogFilePath} : {ioEx.Message}");
            }
            catch (UnauthorizedAccessException authEx)
            {
                Trace.WriteLine($"Accès refusé sur {LogFilePath} : {authEx.Message}");
            }
        }
    }
}
