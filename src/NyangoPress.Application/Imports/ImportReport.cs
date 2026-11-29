namespace NyangoPress.Application.Imports;

/// <summary>
/// Résultat d'un import CSV (cadre réutilisable par Dev 3 pour les clients/commandes).
/// En mode essai (DryRun), rien n'est enregistré : on montre seulement ce qui serait importé et les erreurs.
/// </summary>
public sealed record ImportReport(bool DryRun, int TotalRows, int ImportedRows, IReadOnlyList<ImportRowError> Errors)
{
    public bool Success => Errors.Count == 0;
}

/// <param name="Line">Numéro de ligne dans le fichier (1 = en-tête).</param>
public sealed record ImportRowError(int Line, string? Column, string Message);
