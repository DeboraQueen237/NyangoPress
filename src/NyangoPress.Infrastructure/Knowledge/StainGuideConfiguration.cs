using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NyangoPress.Domain.Knowledge;

namespace NyangoPress.Infrastructure.Knowledge;

public sealed class StainGuideEntryConfiguration : IEntityTypeConfiguration<StainGuideEntry>
{
    public void Configure(EntityTypeBuilder<StainGuideEntry> b)
    {
        b.ToTable("stain_guide_entries");
        b.Property(x => x.Stain).HasMaxLength(100).IsRequired();
        b.Property(x => x.Fabric).HasMaxLength(100).IsRequired();
        b.Property(x => x.Steps).HasMaxLength(4000).IsRequired();
        b.Property(x => x.Products).HasMaxLength(500);
        b.Property(x => x.Warning).HasMaxLength(1000);
        b.Property(x => x.Keywords).HasMaxLength(500);
        b.Property(x => x.Language).HasMaxLength(5);
        b.HasIndex(x => new { x.Stain, x.Fabric, x.Language }).IsUnique();
    }
}
