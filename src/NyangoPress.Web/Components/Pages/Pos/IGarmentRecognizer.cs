namespace NyangoPress.Web.Components.Pages.Pos;

/// <summary>Une proposition de type d'habit, avec un niveau de confiance entre 0 et 1.</summary>
public record GarmentSuggestion(string GarmentId, double Confidence);

/// <summary>
/// Reconnaissance d'un vêtement à partir d'une photo.
/// La vraie implémentation appellera l'API (service d'analyse d'image côté serveur,
/// clé dans les User Secrets, jamais dans Git). Le caissier confirme toujours le choix.
/// </summary>
public interface IGarmentRecognizer
{
    /// <summary>Vrai tant que les résultats sont simulés.</summary>
    bool IsSimulation { get; }

    /// <summary>Retourne au plus 3 propositions, de la plus probable à la moins probable.</summary>
    Task<IReadOnlyList<GarmentSuggestion>> RecognizeAsync(
        byte[] image, string contentType, CancellationToken cancellationToken = default);
}
