using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using NyangoPress.Application.Common;
using NyangoPress.Application.Inventory;
using NyangoPress.Domain.Inventory;

namespace NyangoPress.Api.Endpoints.Inventory;

/// <summary>
/// Stocks (M10). Droits (Policies.cs de Dev 1) :
/// - consulter et déclarer une consommation/perte : StockOutflow (Admin, Manager, Opérateur) ;
/// - catalogue, entrées, ajustements, inventaire, valeur du stock : ManageStock (Admin, Manager).
/// </summary>
public static class InventoryEndpoints
{
    public static WebApplication MapInventoryModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/stock").WithTags("Stocks");

        group.MapGet("/products", GetProductsAsync)
            .RequireAuthorization(Policies.StockOutflow)
            .WithSummary("Liste des produits actifs (belowThreshold=true : seulement les stocks bas).");

        group.MapGet("/products/{id:guid}", GetProductAsync)
            .RequireAuthorization(Policies.StockOutflow)
            .WithSummary("Détail d'un produit.");

        group.MapPost("/products", CreateProductAsync)
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Crée un produit (avec un stock initial facultatif).");

        group.MapPut("/products/{id:guid}", UpdateProductAsync)
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Modifie un produit (pas la quantité : utiliser un mouvement).");

        group.MapDelete("/products/{id:guid}", DeactivateProductAsync)
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Désactive un produit (l'historique est conservé).");

        group.MapGet("/products/{id:guid}/movements", GetMovementsAsync)
            .RequireAuthorization(Policies.StockOutflow)
            .WithSummary("Historique des mouvements d'un produit (from / to au format AAAA-MM-JJ).");

        group.MapPost("/products/{id:guid}/movements", RecordMovementAsync)
            .RequireAuthorization(Policies.StockOutflow)
            .WithSummary("Enregistre un mouvement. Opérateur : Consumption ou Loss uniquement.");

        group.MapGet("/value", GetStockValueAsync)
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Valeur totale du stock (quantité × coût unitaire).");

        return app;
    }

    private static async Task<IResult> GetProductsAsync(IStockService stock, bool? belowThreshold, CancellationToken ct)
        => Results.Ok(await stock.GetProductsAsync(belowThreshold ?? false, ct));

    private static async Task<IResult> GetProductAsync(Guid id, IStockService stock, CancellationToken ct)
        => await stock.GetProductAsync(id, ct) is { } product ? Results.Ok(product) : Results.NotFound();

    private static Task<IResult> CreateProductAsync(CreateProductCommand body, IProductService products, CancellationToken ct)
        => ModuleErrors.Run(async () =>
        {
            var created = await products.CreateAsync(body, ct);
            return Results.Created($"/api/stock/products/{created.Id}", created);
        });

    private static Task<IResult> UpdateProductAsync(Guid id, UpdateProductCommand body, IProductService products, CancellationToken ct)
        => ModuleErrors.Run(async () => Results.Ok(await products.UpdateAsync(id, body, ct)));

    private static Task<IResult> DeactivateProductAsync(Guid id, IProductService products, CancellationToken ct)
        => ModuleErrors.Run(async () =>
        {
            await products.DeactivateAsync(id, ct);
            return Results.NoContent();
        });

    private static async Task<IResult> GetMovementsAsync(Guid id, DateOnly? from, DateOnly? to, IStockService stock, CancellationToken ct)
        => Results.Ok(await stock.GetMovementsAsync(id, from, to, ct));

    private static async Task<IResult> RecordMovementAsync(
        Guid id, RecordMovementRequest body, IStockService stock, IAuthorizationService authorization,
        ClaimsPrincipal user, CancellationToken ct)
    {
        // Un opérateur peut seulement déclarer ce qu'il a utilisé ou perdu ; le reste est réservé aux managers.
        var isOutflow = body.Type is StockMovementType.Consumption or StockMovementType.Loss;
        if (!isOutflow && !(await authorization.AuthorizeAsync(user, Policies.ManageStock)).Succeeded)
            return Results.Forbid();

        return await ModuleErrors.Run(async () =>
            Results.Ok(await stock.RecordMovementAsync(new RecordStockMovementCommand(id, body.Type, body.Quantity, body.Reason), ct)));
    }

    private static async Task<IResult> GetStockValueAsync(IStockService stock, CancellationToken ct)
        => Results.Ok(new { value = await stock.GetStockValueAsync(ct) });
}

/// <param name="Type">"Entry", "Consumption", "Adjustment", "InventoryCount" ou "Loss".</param>
/// <param name="Quantity">Entrée/consommation/perte : le signe est mis automatiquement. Ajustement/inventaire : + ou −.</param>
public sealed record RecordMovementRequest(StockMovementType Type, decimal Quantity, string? Reason);
