using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NyangoPress.Domain.Catalog;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Catalog;

public sealed class GarmentTypeConfiguration : BaseEntityConfiguration<GarmentType>
{
    protected override void ConfigureEntity(EntityTypeBuilder<GarmentType> builder)
    {
        builder.ToTable("catalog_garment_types");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Icon).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ImageUrl).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class ServiceTypeConfiguration : BaseEntityConfiguration<ServiceType>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ServiceType> builder)
    {
        builder.ToTable("catalog_service_types");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class PriceEntryConfiguration : BaseEntityConfiguration<PriceEntry>
{
    protected override void ConfigureEntity(EntityTypeBuilder<PriceEntry> builder)
    {
        builder.ToTable("catalog_price_entries");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.BasePrice).HasPrecision(14, 2);
        builder.HasIndex(x => new { x.GarmentTypeId, x.ServiceTypeId }).IsUnique();
        builder.HasOne(x => x.GarmentType).WithMany().HasForeignKey(x => x.GarmentTypeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.ServiceType).WithMany().HasForeignKey(x => x.ServiceTypeId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PromotionConfiguration : BaseEntityConfiguration<Promotion>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Promotion> builder)
    {
        builder.ToTable("catalog_promotions");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.DiscountPercent).HasPrecision(6, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(14, 2);
        builder.Property(x => x.MaxDiscount).HasPrecision(14, 2);
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class SurchargeConfiguration : BaseEntityConfiguration<Surcharge>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Surcharge> builder)
    {
        builder.ToTable("catalog_surcharges");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Coefficient).HasPrecision(8, 4);
        builder.HasIndex(x => x.Code).IsUnique();
    }
}
