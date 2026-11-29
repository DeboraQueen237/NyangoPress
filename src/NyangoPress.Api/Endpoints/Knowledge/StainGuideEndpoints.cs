using NyangoPress.Api.Endpoints.Inventory;
using NyangoPress.Application.Common;
using NyangoPress.Application.Knowledge;

namespace NyangoPress.Api.Endpoints.Knowledge;

/// <summary>
/// Assistant détachage : fiches « tache × tissu ». Consultation : StockOutflow (tout le personnel du comptoir) ;
/// création / modification : ManageStock (Admin, Manager).
/// </summary>
public static class StainGuideEndpoints
{
    public static WebApplication MapStainGuide(this WebApplication app)
    {
        var group = app.MapGroup("/api/stain-guide").WithTags("Assistant détachage");

        group.MapGet("/", async (string? q, string? fabric, IStainGuideService guide, CancellationToken ct)
                => Results.Ok(await guide.SearchAsync(q, fabric, ct)))
            .RequireAuthorization(Policies.StockOutflow)
            .WithSummary("Recherche une fiche (q = tache ou mot-clé, fabric = tissu).");

        group.MapGet("/{id:guid}", async (Guid id, IStainGuideService guide, CancellationToken ct)
                => await guide.GetByIdAsync(id, ct) is { } entry ? Results.Ok(entry) : Results.NotFound())
            .RequireAuthorization(Policies.StockOutflow)
            .WithSummary("Détail d'une fiche.");

        group.MapPost("/", (SaveStainGuideCommand command, IStainGuideService guide, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    var entry = await guide.SaveAsync(null, command, ct);
                    return Results.Created($"/api/stain-guide/{entry.Id}", entry);
                }))
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Ajoute une fiche (étapes séparées par des retours à la ligne).");

        group.MapPut("/{id:guid}", (Guid id, SaveStainGuideCommand command, IStainGuideService guide, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(await guide.SaveAsync(id, command, ct))))
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Modifie une fiche.");

        return app;
    }
}
