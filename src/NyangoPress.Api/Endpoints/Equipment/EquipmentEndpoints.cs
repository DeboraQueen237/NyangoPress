using NyangoPress.Api.Endpoints.Inventory;
using NyangoPress.Application.Common;
using NyangoPress.Application.Equipment;

namespace NyangoPress.Api.Endpoints.Equipment;

/// <summary>Équipements (machines, presses, fers...) et leur entretien. Droits : ManageStock (Admin, Manager).</summary>
public static class EquipmentEndpoints
{
    public static WebApplication MapEquipmentModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/equipment").WithTags("Équipements").RequireAuthorization(Policies.ManageStock);

        group.MapGet("/", async (bool? includeInactive, IEquipmentService equipment, CancellationToken ct)
                => Results.Ok(await equipment.GetAsync(includeInactive ?? false, ct)))
            .WithSummary("Liste des équipements.");

        group.MapGet("/maintenance-due", async (int? withinDays, IEquipmentService equipment, CancellationToken ct)
                => Results.Ok(await equipment.GetMaintenanceDueAsync(Math.Clamp(withinDays ?? 7, 0, 365), ct)))
            .WithSummary("Équipements dont l'entretien est dû (ou en retard) dans les N prochains jours (7 par défaut).");

        group.MapGet("/{id:guid}", async (Guid id, IEquipmentService equipment, CancellationToken ct)
                => await equipment.GetByIdAsync(id, ct) is { } item ? Results.Ok(item) : Results.NotFound())
            .WithSummary("Détail d'un équipement avec son historique d'entretien.");

        group.MapPost("/", (SaveEquipmentCommand command, IEquipmentService equipment, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    var item = await equipment.CreateAsync(command, ct);
                    return Results.Created($"/api/equipment/{item.Id}", item);
                }))
            .WithSummary("Ajoute un équipement (code unique).");

        group.MapPut("/{id:guid}", (Guid id, SaveEquipmentCommand command, IEquipmentService equipment, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(await equipment.UpdateAsync(id, command, ct))))
            .WithSummary("Modifie un équipement.");

        group.MapDelete("/{id:guid}", (Guid id, IEquipmentService equipment, CancellationToken ct)
                => ModuleErrors.Run(async () => { await equipment.DeactivateAsync(id, ct); return Results.NoContent(); }))
            .WithSummary("Désactive un équipement (l'historique est conservé).");

        group.MapPost("/{id:guid}/maintenances", (Guid id, RecordMaintenanceCommand command, IEquipmentService equipment, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(await equipment.RecordMaintenanceAsync(id, command, ct))))
            .WithSummary("Enregistre un entretien ou une réparation (recalcule la prochaine échéance).");

        return app;
    }
}
