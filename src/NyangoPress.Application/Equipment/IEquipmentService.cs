using NyangoPress.Domain.Equipments;

namespace NyangoPress.Application.Equipment;

/// <summary>Équipements et maintenance (EQP, J5-J6).</summary>
public interface IEquipmentService
{
    Task<IReadOnlyList<EquipmentDto>> GetAsync(bool includeInactive = false, CancellationToken ct = default);
    Task<EquipmentDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<EquipmentDto> CreateAsync(SaveEquipmentCommand command, CancellationToken ct = default);
    Task<EquipmentDto> UpdateAsync(Guid id, SaveEquipmentCommand command, CancellationToken ct = default);
    Task DeactivateAsync(Guid id, CancellationToken ct = default);

    /// <summary>Enregistre une intervention ; une maintenance préventive remet le compteur à zéro.</summary>
    Task<EquipmentDto> RecordMaintenanceAsync(Guid id, RecordMaintenanceCommand command, CancellationToken ct = default);

    /// <summary>Équipements dont la maintenance est due d'ici <paramref name="withinDays"/> jours (ou en retard).</summary>
    Task<IReadOnlyList<EquipmentDto>> GetMaintenanceDueAsync(int withinDays, CancellationToken ct = default);
}

public sealed record SaveEquipmentCommand(
    string Name, string Code, string? Category, string? Brand, string? SerialNumber,
    EquipmentStatus Status, DateOnly? PurchaseDate, int? MaintenanceIntervalDays, DateOnly? LastMaintenanceOn,
    string? Notes, bool IsActive = true);

/// <param name="IsRepair">Vrai = réparation (panne) ; faux = maintenance préventive.</param>
public sealed record RecordMaintenanceCommand(
    DateOnly PerformedOn, string Description, decimal Cost, string? Provider, bool IsRepair, EquipmentStatus? NewStatus);

public sealed record EquipmentDto(
    Guid Id, string Name, string Code, string? Category, string? Brand, string? SerialNumber,
    EquipmentStatus Status, DateOnly? PurchaseDate, int? MaintenanceIntervalDays, DateOnly? LastMaintenanceOn,
    DateOnly? NextMaintenanceDue, string? Notes, bool IsActive, IReadOnlyList<MaintenanceDto> Maintenances);

public sealed record MaintenanceDto(Guid Id, DateOnly PerformedOn, string Description, decimal Cost, string? Provider, bool IsRepair);
