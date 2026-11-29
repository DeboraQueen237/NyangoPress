using NyangoPress.Domain.Delivery;
using NyangoPress.Domain.Orders;

namespace NyangoPress.Application.Common.Events;

public sealed record CustomerCreatedEvent(
    Guid CustomerId,
    string CustomerCode,
    string FullName,
    string Phone) : DomainEvent;

public sealed record OrderCreatedEvent(
    Guid OrderId,
    string TicketNumber,
    Guid CustomerId,
    decimal TotalFcfa,
    DateTimeOffset PromisedAt) : DomainEvent;

public sealed record OrderStatusChangedEvent(
    Guid OrderId,
    string TicketNumber,
    Guid CustomerId,
    OrderStatus PreviousOrderStatus,
    OrderStatus NewOrderStatus,
    Guid ItemId,
    ItemStatus NewItemStatus) : DomainEvent;

public sealed record OrderPickedUpEvent(
    Guid OrderId,
    string TicketNumber,
    Guid CustomerId,
    decimal PaymentCollectedFcfa,
    bool BalanceOverrideUsed) : DomainEvent;

public sealed record OrderCancelledEvent(
    Guid OrderId,
    string TicketNumber,
    Guid CustomerId,
    string? CancellationReason) : DomainEvent;

public sealed record ClaimOpenedEvent(
    Guid ClaimId,
    Guid OrderId,
    string TicketNumber,
    string Title) : DomainEvent;

public sealed record DeliveryStatusChangedEvent(
    Guid DeliveryOrderId,
    Guid OrderId,
    Guid CustomerId,
    string TicketNumber,
    DeliveryStatus Status,
    string OtpCode) : DomainEvent;

public sealed record AuctionLotAwardedEvent(
    Guid LotId,
    string LotNumber,
    string? WinnerName,
    decimal WinningBidFcfa) : DomainEvent;
