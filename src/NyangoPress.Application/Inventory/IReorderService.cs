namespace NyangoPress.Application.Inventory;

/// <summary>Suggestions de réapprovisionnement (J5) : quoi commander, combien, chez qui.</summary>
public interface IReorderService
{
    Task<IReadOnlyList<ReorderSuggestionDto>> GetSuggestionsAsync(CancellationToken ct = default);

    /// <summary>Crée un bon de commande brouillon par fournisseur à partir des suggestions. Renvoie les Id créés.</summary>
    Task<IReadOnlyList<Guid>> CreateDraftPurchaseOrdersAsync(CancellationToken ct = default);
}

/// <param name="OnOrder">Quantité déjà commandée et pas encore reçue (bons brouillon, envoyés ou partiellement reçus).</param>
public sealed record ReorderSuggestionDto(
    Guid ProductId, string ProductName, string Unit,
    decimal QuantityOnHand, decimal MinThreshold, decimal OnOrder, decimal SuggestedQuantity,
    Guid? SupplierId, string? SupplierName, decimal UnitCost);
