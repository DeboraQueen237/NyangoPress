using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NyangoPress.Domain.Equipments;

namespace NyangoPress.Infrastructure.Equipment;

public sealed class EquipmentConfiguration : IEntityTypeConfiguration<Domain.Equipments.Equipment>
{
    public void Configure(EntityTypeBuilder<Domain.Equipments.Equipment> b)
    {
        b.ToTable("equipment");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Category).HasMaxLength(80);
        b.Property(x => x.Brand).HasMaxLength(80);
        b.Property(x => x.SerialNumber).HasMaxLength(80);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Ignore(x => x.NextMaintenanceDue);
        b.HasMany(x => x.Maintenances).WithOne().HasForeignKey(m => m.EquipmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class EquipmentMaintenanceConfiguration : IEntityTypeConfiguration<EquipmentMaintenance>
{
    public void Configure(EntityTypeBuilder<EquipmentMaintenance> b)
    {
        b.ToTable("equipment_maintenances");
        b.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        b.Property(x => x.Cost).HasPrecision(14, 2);
        b.Property(x => x.Provider).HasMaxLength(150);
        b.HasIndex(x => new { x.EquipmentId, x.PerformedOn });
    }
}
