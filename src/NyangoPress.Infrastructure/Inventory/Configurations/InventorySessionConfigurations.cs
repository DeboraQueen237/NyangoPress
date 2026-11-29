using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NyangoPress.Domain.Inventory;

namespace NyangoPress.Infrastructure.Inventory.Configurations;

public sealed class InventorySessionConfiguration : IEntityTypeConfiguration<InventorySession>
{
    public void Configure(EntityTypeBuilder<InventorySession> b)
    {
        b.ToTable("inventory_sessions");
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => x.Status);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.InventorySessionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class InventoryCountLineConfiguration : IEntityTypeConfiguration<InventoryCountLine>
{
    public void Configure(EntityTypeBuilder<InventoryCountLine> b)
    {
        b.ToTable("inventory_count_lines");
        b.Property(x => x.ExpectedQuantity).HasPrecision(12, 3);
        b.Property(x => x.CountedQuantity).HasPrecision(12, 3);
        b.Ignore(x => x.Difference);
        b.HasIndex(x => new { x.InventorySessionId, x.ProductId }).IsUnique();
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
