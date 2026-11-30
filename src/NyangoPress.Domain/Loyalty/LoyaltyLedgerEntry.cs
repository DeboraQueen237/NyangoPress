using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Loyalty;

public enum LoyaltyEntryType
{
    EarnPoints = 1,
    SpendPoints = 2,
    EarnTokens = 3,
    SpendTokens = 4,
    Expiration = 5
}

public class LoyaltyLedgerEntry : BaseEntity
{
    public Guid LoyaltyAccountId { get; set; }
    public LoyaltyEntryType Type { get; set; }
    public int Amount { get; set; }
    public Guid? OrderId { get; set; }
    public string? Reason { get; set; }
    public DateTime? ExpiresAt { get; set; }
}
