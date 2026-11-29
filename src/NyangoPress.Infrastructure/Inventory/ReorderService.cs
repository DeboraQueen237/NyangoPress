using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Inventory;

/// <summary>
/// Suggestion = produits actifs sous leur seuil, en tenant compte de ce qui est déjà commandé.
/// Quantité suggérée : la « quantité de réapprovisionnement » du produit, ou au minimum de quoi remonter
/// au double du seuil ; moins ce qui est déjà en commande.
/// </summary>
public sealed class ReorderService(AppDbContext db, IPurchaseOrderService purchaseOrders) : IReorderService
{
    private static readonly PurchaseOrderStatus[] OpenStatuses =
        [PurchaseOrderStatus.Draft, PurchaseOrderStatus.Sent, PurchaseOrderStatus.PartiallyReceived];

    public static decimal Suggest(decimal onHand, decimal threshold, decimal reorderQuantity, decimal onOrder)
    {
        // Rien à commander si le stock (avec les commandes en cours) dépasse déjà le seuil.
        if (onHand + onOrder > threshold) return 0m;
        var target = Math.Max(reorderQuantity, threshold * 2 - onHand);
        return Math.Max(0m, target - onOrder);
    }

    public async Task<IReadOnlyList<ReorderSuggestionDto>> GetSuggestionsAsync(CancellationToken ct = default)
    {
        var products = await db.Set<Product>().AsNoTracking()
            .Where(p => p.IsActive && p.QuantityOnHand <= p.MinThreshold)
            .ToListAsync(ct);
        if (products.Count == 0) return [];

        var ids = products.Select(p => p.Id).ToList();
        var onOrder = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => OpenStatuses.Contains(o.Status))
            .SelectMany(o => o.Lines)
            .Where(l => ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.QuantityOrdered - l.QuantityReceived) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, ct);

        var supplierIds = products.Where(p => p.DefaultSupplierId != null).Select(p => p.DefaultSupplierId!.Value).Distinct().ToList();
        var suppliers = await db.Set<Supplier>().AsNoTracking()
            .Where(s => supplierIds.Contains(s.Id) && s.IsActive)
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        return products
            .Select(p =>
            {
                var pending = onOrder.GetValueOrDefault(p.Id);
                var supplierId = p.DefaultSupplierId is { } sid && suppliers.ContainsKey(sid) ? sid : (Guid?)null;
                return new ReorderSuggestionDto(p.Id, p.Name, p.Unit, p.QuantityOnHand, p.MinThreshold, pending,
                    Suggest(p.QuantityOnHand, p.MinThreshold, p.ReorderQuantity, pending),
                    supplierId, supplierId is { } id ? suppliers[id] : null, p.UnitCost);
            })
            .Where(s => s.SuggestedQuantity > 0)
            .OrderBy(s => s.SupplierName ?? "~").ThenBy(s => s.ProductName)
            .ToList();
    }

    public async Task<IReadOnlyList<Guid>> CreateDraftPurchaseOrdersAsync(CancellationToken ct = default)
    {
        var suggestions = await GetSuggestionsAsync(ct);
        var created = new List<Guid>();

        // Un brouillon par fournisseur ; les produits sans fournisseur restent dans la liste à traiter à la main.
        foreach (var group in suggestions.Where(s => s.SupplierId != null).GroupBy(s => s.SupplierId!.Value))
        {
            var order = await purchaseOrders.CreateDraftAsync(new CreatePurchaseOrderCommand(
                SupplierId: group.Key,
                ExpectedDate: null,
                Notes: "Créé depuis les suggestions de réapprovisionnement.",
                Lines: group.Select(s => new PurchaseOrderLineInput(s.ProductId, s.SuggestedQuantity, s.UnitCost)).ToList()), ct);
            created.Add(order.Id);
        }
        return created;
    }
}
