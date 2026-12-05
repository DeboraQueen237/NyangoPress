using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Payments;

public class Invoice : BaseEntity
{
    public Guid OrderId { get; set; }
    public long Number { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Total { get; set; }
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
}
