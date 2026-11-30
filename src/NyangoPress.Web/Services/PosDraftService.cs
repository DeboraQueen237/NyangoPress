using NyangoPress.Shared.Orders;

namespace NyangoPress.Web.Services;

/// <summary>
/// Transporte le panier rapide saisi sur /caisse vers l'assistant complet /orders/new.
/// </summary>
public sealed class PosDraftService
{
    private readonly List<CreateOrderItemRequest> _pendingItems = [];

    public IReadOnlyList<CreateOrderItemRequest> PendingItems => _pendingItems;
    public int Count => _pendingItems.Count;

    public void SetPendingItems(IEnumerable<CreateOrderItemRequest> items)
    {
        _pendingItems.Clear();
        _pendingItems.AddRange(items);
    }

    public List<CreateOrderItemRequest> ConsumePendingItems()
    {
        var copy = _pendingItems.ToList();
        _pendingItems.Clear();
        return copy;
    }
}
