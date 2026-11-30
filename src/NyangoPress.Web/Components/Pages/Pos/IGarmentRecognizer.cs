namespace NyangoPress.Web.Components.Pages.Pos;

/// <summary>Une proposition de type d'habit issue du serveur, avec niveau de confiance et note d'analyse.</summary>
public record GarmentSuggestion(string GarmentId, double Confidence, string? GarmentName = null, string? Note = null);

/// <summary>
/// Reconnaissance d'un vêtement à partir d'une photo (appel réel à /api/catalog/recognize-garment).
/// </summary>
public interface IGarmentRecognizer
{
    bool IsSimulation { get; }

    Task<IReadOnlyList<GarmentSuggestion>> RecognizeAsync(
        byte[] image,
        string contentType,
        string? fileName = null,
        CancellationToken cancellationToken = default);
}
