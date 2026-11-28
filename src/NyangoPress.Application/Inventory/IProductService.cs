namespace NyangoPress.Application.Inventory;

/// <summary>
/// Gestion du catalogue des consommables (création, modification, désactivation).
/// Les quantités ne se changent JAMAIS ici : uniquement via IStockService.RecordMovementAsync
/// (ou la réception d'un bon de commande), pour garder l'historique complet.
/// </summary>
public interface IProductService
{
    Task<ProductStockDto> CreateAsync(CreateProductCommand command, CancellationToken ct = default);
    Task<ProductStockDto> UpdateAsync(Guid productId, UpdateProductCommand command, CancellationToken ct = default);

    /// <summary>Désactivation (pas de suppression) : l'historique des mouvements reste consultable.</summary>
    Task DeactivateAsync(Guid productId, CancellationToken ct = default);
}

/// <param name="InitialQuantity">Stock de départ (0 si aucun). Crée un mouvement « Entry » tracé.</param>
public sealed record CreateProductCommand(
    string Name,
    string Sku,
    string Unit,
    decimal MinThreshold,
    decimal ReorderQuantity,
    decimal UnitCost,
    Guid? DefaultSupplierId,
    decimal InitialQuantity = 0m);

public sealed record UpdateProductCommand(
    string Name,
    string Unit,
    decimal MinThreshold,
    decimal ReorderQuantity,
    decimal UnitCost,
    Guid? DefaultSupplierId,
    bool IsActive = true);
