namespace NyangoPress.Domain.Common;

/// <summary>
/// Base entity for Dev 2 business aggregates adding optimistic concurrency versioning on top of <see cref="BaseEntity"/>.
/// </summary>
public abstract class Dev2Entity : BaseEntity
{
    public long RowVersion { get; set; } = 1;
    public DateTimeOffset? DeletedAt { get; set; }
}
