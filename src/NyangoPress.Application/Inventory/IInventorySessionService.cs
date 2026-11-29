namespace NyangoPress.Application.Inventory;

/// <summary>Inventaires physiques (J5) : comptage, écarts, validation qui ajuste le stock.</summary>
public interface IInventorySessionService
{
    Task<IReadOnlyList<InventorySessionSummaryDto>> GetAsync(CancellationToken ct = default);
    Task<InventorySessionDto?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Démarre une session avec tous les produits actifs (une seule session ouverte à la fois).</summary>
    Task<InventorySessionDto> StartAsync(string? notes, CancellationToken ct = default);

    /// <summary>Enregistre des quantités comptées (on peut compter en plusieurs fois, et corriger).</summary>
    Task<InventorySessionDto> RecordCountsAsync(Guid sessionId, IReadOnlyList<CountInput> counts, CancellationToken ct = default);

    /// <summary>Applique les écarts au stock (un mouvement InventoryCount par produit compté avec écart).</summary>
    Task<InventorySessionDto> ValidateAsync(Guid sessionId, CancellationToken ct = default);

    Task CancelAsync(Guid sessionId, CancellationToken ct = default);
}

public sealed record CountInput(Guid ProductId, decimal CountedQuantity);

public sealed record InventorySessionSummaryDto(
    Guid Id, string Status, DateTimeOffset StartedAt, DateTimeOffset? ClosedAt, int ProductCount, int CountedCount);

public sealed record InventorySessionDto(
    Guid Id, string Status, DateTimeOffset StartedAt, DateTimeOffset? ClosedAt, string? Notes,
    IReadOnlyList<InventoryLineDto> Lines, int CountedCount, int DifferenceCount, decimal DifferenceValue);

/// <param name="DifferenceValue">Écart × coût unitaire (perte si négatif).</param>
public sealed record InventoryLineDto(
    Guid ProductId, string ProductName, string Unit, decimal ExpectedQuantity, decimal? CountedQuantity,
    decimal? Difference, decimal DifferenceValue);
