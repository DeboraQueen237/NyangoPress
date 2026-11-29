using NyangoPress.Domain.Common;

// Espace de noms au pluriel pour éviter le conflit avec le nom de la classe Equipment.
namespace NyangoPress.Domain.Equipments;

public enum EquipmentStatus
{
    Operational = 0,
    UnderMaintenance = 1,
    OutOfService = 2
}

/// <summary>Machine ou matériel du pressing (lave-linge, sécheuse, presse, fer, chaudière...).</summary>
public class Equipment : BaseEntity
{
    public string Name { get; set; } = default!;
    /// <summary>Code interne unique (étiquette sur la machine), ex. "LL-01".</summary>
    public string Code { get; set; } = default!;
    public string? Category { get; set; }
    public string? Brand { get; set; }
    public string? SerialNumber { get; set; }
    public EquipmentStatus Status { get; set; } = EquipmentStatus.Operational;
    public DateOnly? PurchaseDate { get; set; }
    /// <summary>Intervalle entre deux maintenances préventives, en jours (null = pas de maintenance planifiée).</summary>
    public int? MaintenanceIntervalDays { get; set; }
    public DateOnly? LastMaintenanceOn { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;

    public List<EquipmentMaintenance> Maintenances { get; set; } = new();

    /// <summary>Prochaine maintenance prévue : dernière maintenance (ou achat) + intervalle.</summary>
    public DateOnly? NextMaintenanceDue =>
        MaintenanceIntervalDays is not { } days ? null
        : (LastMaintenanceOn ?? PurchaseDate)?.AddDays(days);
}

/// <summary>Intervention réalisée sur un équipement (préventive ou réparation).</summary>
public class EquipmentMaintenance : BaseEntity
{
    public Guid EquipmentId { get; set; }
    public DateOnly PerformedOn { get; set; }
    public string Description { get; set; } = default!;
    public decimal Cost { get; set; }
    public string? Provider { get; set; }
    public bool IsRepair { get; set; }
    public Guid? RecordedByUserId { get; set; }
}
