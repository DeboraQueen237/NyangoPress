namespace NyangoPress.Shared.Inventory;

public enum StockMovementTypeDto
{
    Entry = 1,
    Consumption = 2,
    Loss = 3,
    Adjustment = 4,
    PurchaseReceipt = 5,
    InventoryCount = 6
}

public sealed record ProductStockDto(
    Guid Id,
    string Name,
    string Sku,
    string Unit,
    decimal QuantityOnHand,
    decimal MinThreshold,
    decimal UnitCost,
    bool IsBelowThreshold,
    bool IsOutOfStock);

public sealed record StockMovementDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    StockMovementTypeDto Type,
    decimal Quantity,
    decimal QuantityAfter,
    Guid PerformedByUserId,
    string? Reason,
    DateTimeOffset OccurredAt);

public sealed record CreateProductRequest(
    string Name,
    string Sku,
    string Unit,
    decimal MinThreshold,
    decimal ReorderQuantity,
    decimal UnitCost,
    Guid? DefaultSupplierId,
    decimal InitialQuantity = 0m);

public sealed record RecordMovementRequest(
    StockMovementTypeDto Type,
    decimal Quantity,
    string? Reason);

public sealed record StockValueDto(decimal TotalValue);
