using NyangoPress.Application.Common;
using NyangoPress.Application.Imports;
using NyangoPress.Application.Inventory;

namespace NyangoPress.Api.Endpoints.Inventory;

/// <summary>
/// Outils de stock (J5-J6) : suggestions de réapprovisionnement, sessions d'inventaire, import CSV du catalogue.
/// Droits : ManageStock (Admin, Manager) ; création des bons de commande : ManageSuppliers.
/// </summary>
public static class StockToolsEndpoints
{
    private const long MaxImportBytes = 2 * 1024 * 1024; // 2 Mo

    public static WebApplication MapStockTools(this WebApplication app)
    {
        var stock = app.MapGroup("/api/stock").WithTags("Stocks");

        stock.MapGet("/reorder-suggestions", async (IReorderService reorder, CancellationToken ct)
                => Results.Ok(await reorder.GetSuggestionsAsync(ct)))
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Produits à recommander, avec la quantité conseillée (commandes en cours déduites).");

        stock.MapPost("/reorder-suggestions/purchase-orders", (IReorderService reorder, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(new { PurchaseOrderIds = await reorder.CreateDraftPurchaseOrdersAsync(ct) })))
            .RequireAuthorization(Policies.ManageSuppliers)
            .WithSummary("Crée un bon de commande brouillon par fournisseur à partir des suggestions.");

        stock.MapPost("/products/import", ImportProductsAsync)
            .RequireAuthorization(Policies.ManageStock)
            .DisableAntiforgery()
            .WithSummary("Importe des produits depuis un CSV (champ « file »). dryRun=true : vérification seule.");

        stock.MapGet("/products/import/template", ()
                => Results.File(System.Text.Encoding.UTF8.GetBytes(ProductCsvTemplate), "text/csv", "modele-produits.csv"))
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Télécharge le modèle CSV d'import des produits.");

        var inventories = stock.MapGroup("/inventories").RequireAuthorization(Policies.ManageStock);

        inventories.MapGet("/", async (IInventorySessionService sessions, CancellationToken ct)
                => Results.Ok(await sessions.GetAsync(ct)))
            .WithSummary("Liste des sessions d'inventaire.");

        inventories.MapGet("/{id:guid}", async (Guid id, IInventorySessionService sessions, CancellationToken ct)
                => await sessions.GetByIdAsync(id, ct) is { } session ? Results.Ok(session) : Results.NotFound())
            .WithSummary("Détail d'une session (quantités attendues, comptées, écarts).");

        inventories.MapPost("/", (StartInventoryRequest? request, IInventorySessionService sessions, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    var session = await sessions.StartAsync(request?.Notes, ct);
                    return Results.Created($"/api/stock/inventories/{session.Id}", session);
                }))
            .WithSummary("Ouvre une session d'inventaire (une seule ouverte à la fois).");

        inventories.MapPut("/{id:guid}/counts", (Guid id, IReadOnlyList<CountInput> counts, IInventorySessionService sessions, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(await sessions.RecordCountsAsync(id, counts, ct))))
            .WithSummary("Enregistre les quantités comptées (peut être appelé plusieurs fois).");

        inventories.MapPost("/{id:guid}/validate", (Guid id, IInventorySessionService sessions, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(await sessions.ValidateAsync(id, ct))))
            .WithSummary("Valide l'inventaire : les écarts deviennent des mouvements « InventoryCount ».");

        inventories.MapPost("/{id:guid}/cancel", (Guid id, IInventorySessionService sessions, CancellationToken ct)
                => ModuleErrors.Run(async () => { await sessions.CancelAsync(id, ct); return Results.NoContent(); }))
            .WithSummary("Annule une session ouverte (aucun mouvement créé).");

        return app;
    }

    private const string ProductCsvTemplate =
        "Nom;Reference;Unite;Seuil;QuantiteReappro;CoutUnitaire;StockInitial;Fournisseur\r\n";

    /// <summary>Lecture manuelle du formulaire (pas de [FromForm]) pour contrôler la taille et l'encodage.</summary>
    private static async Task<IResult> ImportProductsAsync(HttpRequest request, IProductImportService importer, bool? dryRun, CancellationToken ct)
    {
        if (!request.HasFormContentType)
            return Results.Problem("Envoyer le fichier en multipart/form-data (champ « file »).", statusCode: StatusCodes.Status400BadRequest);

        var form = await request.ReadFormAsync(ct);
        var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
            return Results.Problem("Fichier CSV manquant ou vide.", statusCode: StatusCodes.Status400BadRequest);
        if (file.Length > MaxImportBytes)
            return Results.Problem("Fichier trop volumineux (2 Mo maximum).", statusCode: StatusCodes.Status413PayloadTooLarge);

        string csv;
        using (var reader = new StreamReader(file.OpenReadStream(), System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            csv = await reader.ReadToEndAsync(ct);

        return await ModuleErrors.Run(async () =>
        {
            var report = await importer.ImportAsync(csv, dryRun ?? false, ct);
            return report.Errors.Count == 0 ? Results.Ok(report) : Results.UnprocessableEntity(report);
        });
    }

    public sealed record StartInventoryRequest(string? Notes);
}
