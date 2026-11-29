using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Catalog;

public class Surcharge : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Coefficient { get; set; } = 1m;
    public bool IsActive { get; set; } = true;
}
