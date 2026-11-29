using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NyangoPress.Domain.Settings;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Settings;

public sealed class SettingConfiguration : BaseEntityConfiguration<Setting>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Setting> builder)
    {
        builder.ToTable("Settings");
        builder.Property(s => s.Key).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Value).HasMaxLength(1000).IsRequired();
        builder.HasIndex(s => new { s.BranchId, s.Key }).IsUnique();
    }
}
