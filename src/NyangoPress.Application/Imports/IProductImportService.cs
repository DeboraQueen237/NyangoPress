namespace NyangoPress.Application.Imports;

/// <summary>Reprise des données : import du catalogue de consommables depuis un fichier CSV.</summary>
public interface IProductImportService
{
    /// <param name="dryRun">true : vérifie seulement le fichier et renvoie le rapport, sans rien créer.</param>
    Task<ImportReport> ImportAsync(string csv, bool dryRun, CancellationToken ct = default);
}
