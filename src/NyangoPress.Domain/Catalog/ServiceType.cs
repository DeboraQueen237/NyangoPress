using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Catalog;

public class ServiceType : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
