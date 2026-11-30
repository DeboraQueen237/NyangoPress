using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Catalog;

public class ServiceType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public int StandardHours { get; set; } = 24;
    public bool IsActive { get; set; } = true;
}
