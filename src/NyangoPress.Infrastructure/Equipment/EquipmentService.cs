using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Equipment;
using NyangoPress.Application.Inventory;
using NyangoPress.Domain.Equipments;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Persistence;
using EquipmentEntity = NyangoPress.Domain.Equipments.Equipment;

namespace NyangoPress.Infrastructure.Equipment;

/// <summary>Équipements et historique de maintenance. Même convention d'erreurs que StockService.</summary>
public sealed class EquipmentService(AppDbContext db, IOperatorContext operatorContext, JobClock clock) : IEquipmentService
{
    public async Task<IReadOnlyList<EquipmentDto>> GetAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        var query = db.Set<EquipmentEntity>().AsNoTracking().Include(e => e.Maintenances).AsQueryable();
        if (!includeInactive) query = query.Where(e => e.IsActive);
        var items = await query.OrderBy(e => e.Code).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<EquipmentDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var e = await db.Set<EquipmentEntity>().AsNoTracking().Include(x => x.Maintenances).FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null ? null : ToDto(e);
    }

    public async Task<EquipmentDto> CreateAsync(SaveEquipmentCommand command, CancellationToken ct = default)
    {
        var equipment = new EquipmentEntity();
        await ApplyAsync(equipment, command, isNew: true, ct);
        db.Set<EquipmentEntity>().Add(equipment);
        await db.SaveChangesAsync(ct);
        return (await GetByIdAsync(equipment.Id, ct))!;
    }

    public async Task<EquipmentDto> UpdateAsync(Guid id, SaveEquipmentCommand command, CancellationToken ct = default)
    {
        var equipment = await db.Set<EquipmentEntity>().FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new KeyNotFoundException("Équipement introuvable.");
        await ApplyAsync(equipment, command, isNew: false, ct);
        await db.SaveChangesAsync(ct);
        return (await GetByIdAsync(id, ct))!;
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var equipment = await db.Set<EquipmentEntity>().FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new KeyNotFoundException("Équipement introuvable.");
        equipment.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    public async Task<EquipmentDto> RecordMaintenanceAsync(Guid id, RecordMaintenanceCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var equipment = await db.Set<EquipmentEntity>().FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new KeyNotFoundException("Équipement introuvable.");

        if (command.PerformedOn > clock.Today)
            throw new ArgumentException("La date d'intervention ne peut pas être dans le futur.");
        StockService.EnsureNotNegative(command.Cost, "coût");

        db.Set<EquipmentMaintenance>().Add(new EquipmentMaintenance
        {
            EquipmentId = equipment.Id,
            PerformedOn = command.PerformedOn,
            Description = StockService.Required(command.Description, 1000, "description"),
            Cost = command.Cost,
            Provider = StockService.Clean(command.Provider, 150),
            IsRepair = command.IsRepair,
            RecordedByUserId = operatorContext.UserId
        });

        // Une maintenance préventive (pas une réparation) relance le compteur de la prochaine échéance.
        if (!command.IsRepair && (equipment.LastMaintenanceOn is null || command.PerformedOn > equipment.LastMaintenanceOn))
            equipment.LastMaintenanceOn = command.PerformedOn;
        if (command.NewStatus is { } status)
            equipment.Status = status;

        await db.SaveChangesAsync(ct);
        return (await GetByIdAsync(id, ct))!;
    }

    public async Task<IReadOnlyList<EquipmentDto>> GetMaintenanceDueAsync(int withinDays, CancellationToken ct = default)
    {
        var limit = clock.Today.AddDays(Math.Max(0, withinDays));
        var all = await GetAsync(includeInactive: false, ct);
        return all.Where(e => e.NextMaintenanceDue is { } due && due <= limit && e.Status != EquipmentStatus.OutOfService)
            .OrderBy(e => e.NextMaintenanceDue)
            .ToList();
    }

    private async Task ApplyAsync(EquipmentEntity e, SaveEquipmentCommand c, bool isNew, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        var code = StockService.Required(c.Code, 30, "code").ToUpperInvariant();
        if (c.MaintenanceIntervalDays is < 1 or > 3650)
            throw new ArgumentException("L'intervalle de maintenance doit être compris entre 1 et 3650 jours.");

        var codeTaken = await db.Set<EquipmentEntity>().IgnoreQueryFilters()
            .AnyAsync(x => x.Code == code && (isNew || x.Id != e.Id), ct);
        if (codeTaken)
            throw new InvalidOperationException($"Le code {code} est déjà utilisé.");

        e.Name = StockService.Required(c.Name, 150, "nom");
        e.Code = code;
        e.Category = StockService.Clean(c.Category, 80);
        e.Brand = StockService.Clean(c.Brand, 80);
        e.SerialNumber = StockService.Clean(c.SerialNumber, 80);
        e.Status = c.Status;
        e.PurchaseDate = c.PurchaseDate;
        e.MaintenanceIntervalDays = c.MaintenanceIntervalDays;
        e.LastMaintenanceOn = c.LastMaintenanceOn;
        e.Notes = StockService.Clean(c.Notes, 1000);
        e.IsActive = c.IsActive;
    }

    private static EquipmentDto ToDto(EquipmentEntity e) => new(
        e.Id, e.Name, e.Code, e.Category, e.Brand, e.SerialNumber, e.Status, e.PurchaseDate, e.MaintenanceIntervalDays,
        e.LastMaintenanceOn, e.NextMaintenanceDue, e.Notes, e.IsActive,
        e.Maintenances.OrderByDescending(m => m.PerformedOn)
            .Select(m => new MaintenanceDto(m.Id, m.PerformedOn, m.Description, m.Cost, m.Provider, m.IsRepair)).ToList());
}
