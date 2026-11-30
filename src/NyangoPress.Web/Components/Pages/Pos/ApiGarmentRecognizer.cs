using NyangoPress.Shared.Catalog;
using NyangoPress.Web.Services;

namespace NyangoPress.Web.Components.Pages.Pos;

/// <summary>
/// Implémentation réelle de reconnaissance d'habit reliée à l'API serveur /api/catalog/recognize-garment.
/// </summary>
public sealed class ApiGarmentRecognizer(ApiClient api) : IGarmentRecognizer
{
    public bool IsSimulation => false;

    public async Task<IReadOnlyList<GarmentSuggestion>> RecognizeAsync(
        byte[] image,
        string contentType,
        string? fileName = null,
        CancellationToken cancellationToken = default)
    {
        var req = new RecognizeGarmentRequest(Convert.ToBase64String(image), fileName, contentType);
        var res = await api.RecognizeGarmentAsync(req);
        if (!res.IsSuccess || res.Data is null)
        {
            return [];
        }

        return res.Data
            .Select(s => new GarmentSuggestion(s.GarmentCode, s.Confidence, s.GarmentName, s.AnalysisNote))
            .ToList();
    }
}
