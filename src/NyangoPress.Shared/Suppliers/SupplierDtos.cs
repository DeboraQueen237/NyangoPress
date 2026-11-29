namespace NyangoPress.Shared.Suppliers;

public enum PurchaseOrderStatusDto
{
    Draft = 1,
    Sent = 2,
    PartiallyReceived = 3,
    Received = 4,
    Cancelled = 5
}

public sealed record SupplierDto(
    Guid Id,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? WhatsApp,
    string? Address,
    int LeadTimeDays,
    string? Notes,
    bool IsActive);

public sealed record SaveSupplierRequest(
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? WhatsApp,
    string? Address,
    int LeadTimeDays = 3,
    string? Notes = null,
    bool IsActive = true);

public sealed record PurchaseOrderDto(
    Guid Id,
    string Number,
    Guid SupplierId,
    string SupplierName,
    PurchaseOrderStatusDto Status,
    DateOnly? ExpectedDate,
    decimal Total,
    IReadOnlyList<PurchaseOrderLineDto> Lines);

public sealed record PurchaseOrderLineDto(
    Guid ProductId,
    string ProductName,
    decimal QuantityOrdered,
    decimal QuantityReceived,
    decimal UnitPrice);

public sealed record CreatePurchaseOrderRequest(
    Guid SupplierId,
    DateOnly? ExpectedDate,
    string? Notes,
    IReadOnlyList<PurchaseOrderLineInputDto> Lines);

public sealed record PurchaseOrderLineInputDto(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice);

public sealed record ReceivePurchaseOrderRequest(
    IReadOnlyList<ReceivedLineInputDto> Lines);

public sealed record ReceivedLineInputDto(
    Guid ProductId,
    decimal QuantityReceived);

public sealed record CancelPurchaseOrderRequest(
    string Reason);
