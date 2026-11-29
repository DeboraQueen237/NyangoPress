using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Inventory;

public enum InventorySessionStatus
{
    Open = 0,       // comptage en cours
    Validated = 1,  // écarts appliqués au stock
    Cancelled = 2
}

/// <summary>
/// Session d'inventaire (J5) : on fige le stock théorique de chaque produit au démarrage,
/// on saisit les quantités comptées, puis la validation crée un mouvement « InventoryCount » par écart.
/// </summary>
public class InventorySession : BaseEntity
{
    public InventorySessionStatus Status { get; set; } = InventorySessionStatus.Open;
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid StartedByUserId { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? ClosedByUserId { get; set; }
    public string? Notes { get; set; }

    public List<InventoryCountLine> Lines { get; set; } = new();
}

public class InventoryCountLine : BaseEntity
{
    public Guid InventorySessionId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = default!;

    /// <summary>Stock théorique au démarrage de la session.</summary>
    public decimal ExpectedQuantity { get; set; }
    /// <summary>Null tant que le produit n'a pas été compté.</summary>
    public decimal? CountedQuantity { get; set; }
    public DateTimeOffset? CountedAt { get; set; }
    public Guid? CountedByUserId { get; set; }

    /// <summary>Écart compté − théorique (null si pas encore compté).</summary>
    public decimal? Difference => CountedQuantity - ExpectedQuantity;
}
