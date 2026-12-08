using NyangoPress.Api.Endpoints.Inventory;
using NyangoPress.Application.Common;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Documents;

namespace NyangoPress.Api.Endpoints.Suppliers;

/// <summary>Fournisseurs et bons de commande (SUP). Réservé à la politique ManageSuppliers (Admin, Manager).</summary>
public static class SuppliersEndpoints
{
    public static WebApplication MapSuppliersModule(this WebApplication app)
    {
        var suppliers = app.MapGroup("/api/suppliers")
            .WithTags("Fournisseurs")
            .RequireAuthorization(Policies.ManageSuppliers);

        suppliers.MapGet("/", async (ISupplierService service, bool? includeInactive, CancellationToken ct)
                => Results.Ok(await service.GetAsync(includeInactive ?? false, ct)))
            .WithSummary("Liste des fournisseurs.");

        suppliers.MapGet("/{id:guid}", async (Guid id, ISupplierService service, CancellationToken ct)
                => await service.GetByIdAsync(id, ct) is { } s ? Results.Ok(s) : Results.NotFound())
            .WithSummary("Détail d'un fournisseur.");

        suppliers.MapPost("/", (SaveSupplierCommand body, ISupplierService service, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    var created = await service.CreateAsync(body, ct);
                    return Results.Created($"/api/suppliers/{created.Id}", created);
                }))
            .WithSummary("Crée un fournisseur.");

        suppliers.MapPut("/{id:guid}", (Guid id, SaveSupplierCommand body, ISupplierService service, CancellationToken ct)
                => ModuleErrors.Run(async () => Results.Ok(await service.UpdateAsync(id, body, ct))))
            .WithSummary("Modifie un fournisseur.");

        suppliers.MapDelete("/{id:guid}", (Guid id, ISupplierService service, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    await service.DeactivateAsync(id, ct);
                    return Results.NoContent();
                }))
            .WithSummary("Désactive un fournisseur.");

        var orders = app.MapGroup("/api/purchase-orders")
            .WithTags("Bons de commande")
            .RequireAuthorization(Policies.ManageSuppliers);

        orders.MapGet("/", async (IPurchaseOrderService service, PurchaseOrderStatus? status, CancellationToken ct)
                => Results.Ok(await service.GetAsync(status, ct)))
            .WithSummary("Liste des bons de commande (filtre facultatif par statut).");

        orders.MapGet("/{id:guid}", async (Guid id, IPurchaseOrderService service, CancellationToken ct)
                => await service.GetByIdAsync(id, ct) is { } o ? Results.Ok(o) : Results.NotFound())
            .WithSummary("Détail d'un bon de commande.");

        orders.MapGet("/{id:guid}/pdf", async (Guid id, DocumentService docs, CancellationToken ct) =>
        {
            var res = await docs.GeneratePurchaseOrderPdfAsync(id, ct);
            return res is null ? Results.NotFound() : Results.File(res.Value.Pdf, "application/pdf", res.Value.FileName);
        }).WithSummary("Télécharge le bon de commande fournisseur PDF avec code et QR unique.");

        orders.MapPost("/", (CreatePurchaseOrderCommand body, IPurchaseOrderService service, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    var created = await service.CreateDraftAsync(body, ct);
                    return Results.Created($"/api/purchase-orders/{created.Id}", created);
                }))
            .WithSummary("Crée un bon de commande en brouillon (numéro BC-AAAA-NNNN automatique).");

        orders.MapPost("/{id:guid}/send", (Guid id, IPurchaseOrderService service, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    await service.SendToSupplierAsync(id, ct);
                    return Results.Accepted();
                }))
            .WithSummary("Envoie le bon au fournisseur (e-mail, sinon WhatsApp, sinon SMS).");

        orders.MapPost("/{id:guid}/receive", (Guid id, ReceiveRequest body, IPurchaseOrderService service, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                    Results.Ok(await service.ReceiveAsync(new ReceivePurchaseOrderCommand(id, body.Lines ?? Array.Empty<ReceivedLineInput>()), ct))))
            .WithSummary("Réception totale ou partielle : le stock est augmenté automatiquement.");

        orders.MapPost("/{id:guid}/cancel", (Guid id, CancelRequest body, IPurchaseOrderService service, CancellationToken ct)
                => ModuleErrors.Run(async () =>
                {
                    await service.CancelAsync(id, body.Reason ?? string.Empty, ct);
                    return Results.NoContent();
                }))
            .WithSummary("Annule un bon (impossible s'il est déjà partiellement reçu).");

        return app;
    }
}

public sealed record ReceiveRequest(IReadOnlyList<ReceivedLineInput>? Lines);
public sealed record CancelRequest(string? Reason);
