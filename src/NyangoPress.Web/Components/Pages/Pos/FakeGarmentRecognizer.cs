namespace NyangoPress.Web.Components.Pages.Pos;

/// <summary>
/// Simulation : propose des types d'habits à partir du contenu de la photo (toujours les mêmes
/// pour une même photo). Ne reconnaît rien en réalité.
/// </summary>
public sealed class FakeGarmentRecognizer : IGarmentRecognizer
{
    public bool IsSimulation => true;

    public async Task<IReadOnlyList<GarmentSuggestion>> RecognizeAsync(
        byte[] image, string contentType, CancellationToken cancellationToken = default)
    {
        await Task.Delay(700, cancellationToken); // simule le temps d'analyse

        var all = FakeGarments.All;
        var hash = image.Aggregate(17, (h, b) => unchecked(h * 31 + b));
        var start = (hash & int.MaxValue) % all.Length;

        return new[]
        {
            new GarmentSuggestion(all[start].Id, 0.82),
            new GarmentSuggestion(all[(start + 1) % all.Length].Id, 0.11),
            new GarmentSuggestion(all[(start + 5) % all.Length].Id, 0.04)
        };
    }
}
