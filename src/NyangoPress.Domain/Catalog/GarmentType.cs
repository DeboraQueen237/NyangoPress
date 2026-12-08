using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Catalog;

public class GarmentType : BaseEntity
{
    public string Code
    {
        get;
        set => field = value?.Trim().ToUpperInvariant() ?? string.Empty;
    } = string.Empty;

    public string Name
    {
        get;
        set => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    public string NameEn
    {
        get;
        set => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    public string Category
    {
        get;
        set => field = string.IsNullOrWhiteSpace(value) ? "Hauts" : value.Trim();
    } = "Hauts";

    public string Icon { get; set; } = "Checkroom";
    public string ImageUrl { get; set; } = "_content/NyangoPress.UI/garments/shirt.svg";
    public bool IsActive { get; set; } = true;

    public override string Describe() => $"{Name} [{Code}] ({Category})";
}
