using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Catalog;

public class GarmentType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string Category { get; set; } = "Hauts";
    public string Icon { get; set; } = "Checkroom";
    public string ImageUrl { get; set; } = "_content/NyangoPress.UI/garments/shirt.svg";
    public bool IsActive { get; set; } = true;
}
