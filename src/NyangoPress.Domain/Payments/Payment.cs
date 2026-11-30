using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Payments;

public enum PaymentMethod
{
    Cash = 1,
    MobileMoney = 2,
    Card = 3,
    BankTransfer = 4
}

public enum PaymentKind
{
    Full = 1,
    Deposit = 2,
    Partial = 3,
    OnDelivery = 4
}

public class Payment : BaseEntity
{
    public Guid OrderId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentKind Kind { get; set; }
    public string? TransactionReference { get; set; }
    public DateTime PaidAt { get; set; } = DateTime.UtcNow;
}
