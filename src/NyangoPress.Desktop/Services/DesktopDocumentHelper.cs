using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Sauvegarde, ouverture et impression des documents PDF (factures A4, tickets 80mm, étiquettes QR, bons de commande)
/// et liens GPS externes directement depuis l'application Desktop Windows.
/// </summary>
public static class DesktopDocumentHelper
{
    public static bool SaveAndOpenPdf(string suggestedFileName, byte[] pdfBytes, bool askSaveDialog = false)
    {
        if (pdfBytes.Length == 0) return false;

        string targetPath;
        if (askSaveDialog)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = suggestedFileName,
                DefaultExt = "pdf",
                Filter = "Document PDF (*.pdf)|*.pdf|Tous les fichiers (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return false;
            targetPath = dlg.FileName;
        }
        else
        {
            var docsDir = Path.Combine(DesktopSettingsStore.AppDataRoot, "documents");
            Directory.CreateDirectory(docsDir);
            targetPath = Path.Combine(docsDir, suggestedFileName);
        }

        File.WriteAllBytes(targetPath, pdfBytes);
        OpenExternal(targetPath);
        return true;
    }

    public static void OpenExternal(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DesktopDiagnostics.LogError("OpenExternal", ex);
        }
        catch (InvalidOperationException ex)
        {
            DesktopDiagnostics.LogError("OpenExternal", ex);
        }
    }
}
