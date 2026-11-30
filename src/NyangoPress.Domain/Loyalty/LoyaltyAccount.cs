using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Loyalty;

public class LoyaltyAccount : BaseEntity
{
    public Guid CustomerId { get; set; }
    public int PointsBalance { get; set; }
    public int TokensBalance { get; set; }
    public string Tier { get; set; } = "Bronze";
}
