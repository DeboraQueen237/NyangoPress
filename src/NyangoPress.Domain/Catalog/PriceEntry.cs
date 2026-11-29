using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Catalog;

public class PriceEntry : BaseEntity
{
    public Guid GarmentTypeId { get; set; }
    public GarmentType? GarmentType { get; set; }

    public Guid ServiceTypeId { get; set; }
    public ServiceType? ServiceType { get; set; }

    public decimal BasePrice { get; set; }
    public bool IsActive { get; set; } = true;
}
