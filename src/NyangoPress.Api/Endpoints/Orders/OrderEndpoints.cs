using Microsoft.AspNetCore.Mvc;
using NyangoPress.Api.Common;
using NyangoPress.Application.Common;
using NyangoPress.Application.Orders;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Api.Endpoints.Orders;

public static class OrderEndpoints
{
    public static void MapOrdersModuleEndpoints(this WebApplication app)
    {
        var catalog = app.MapGroup("/api/catalog").WithTags("CatalogOptions");
        catalog.MapGet("/options", (IPricingService pricing) => Results.Ok(new
        {
            Garments = pricing.GetGarments(),
            Services = pricing.GetServices()
        })).RequireAuthorization(Policies.OperationalDashboard);

        app.MapGet("/api/files/{**relativePath}", async (string relativePath, IFileStorage storage, CancellationToken ct) =>
        {
            var stream = await storage.OpenReadAsync(relativePath, ct);
            if (stream is null)
            {
                return Results.NotFound();
            }

            var contentType = Path.GetExtension(relativePath).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".pdf" => "application/pdf",
                _ => "image/png"
            };
            return Results.Stream(stream, contentType);
        }).RequireAuthorization(Policies.Authenticated);

        var orders = app.MapGroup("/api/orders").WithTags("Orders");

        orders.MapGet("/", async ([AsParameters] OrderQueryParams query, IOrderService service, CancellationToken ct)
            => Results.Ok(await service.SearchAsync(query, ct)))
            .RequireAuthorization(Policies.OperationalDashboard);

        orders.MapGet("/{id:guid}", async (Guid id, IOrderService service, CancellationToken ct)
            => (await service.GetByIdAsync(id, ct)).ToHttpResult())
            .RequireAuthorization(Policies.OperationalDashboard);

        orders.MapGet("/{id:guid}/invoice.pdf", async (Guid id, DocumentService docs, CancellationToken ct) =>
        {
            var res = await docs.GenerateInvoicePdfAsync(id, ct);
            return res is null ? Results.NotFound() : Results.File(res.Value.Pdf, "application/pdf", res.Value.FileName);
        }).RequireAuthorization(Policies.OperationalDashboard);

        orders.MapGet("/{id:guid}/ticket.pdf", async (Guid id, DocumentService docs, CancellationToken ct) =>
        {
            var res = await docs.GenerateThermalTicketPdfAsync(id, ct);
            return res is null ? Results.NotFound() : Results.File(res.Value.Pdf, "application/pdf", res.Value.FileName);
        }).RequireAuthorization(Policies.OperationalDashboard);

        orders.MapGet("/{id:guid}/tags.pdf", async (Guid id, DocumentService docs, CancellationToken ct) =>
        {
            var res = await docs.GenerateGarmentTagsPdfAsync(id, ct);
            return res is null ? Results.NotFound() : Results.File(res.Value.Pdf, "application/pdf", res.Value.FileName);
        }).RequireAuthorization(Policies.OperationalDashboard);

        orders.MapGet("/by-ticket/{ticketNumber}", async (string ticketNumber, IOrderService service, CancellationToken ct)
            => (await service.GetByTicketAsync(ticketNumber, ct)).ToHttpResult())
            .RequireAuthorization(Policies.OperationalDashboard);

        orders.MapPost("/preview-price", async (OrderPricePreviewRequest request, IOrderService service, CancellationToken ct)
            => (await service.PreviewPriceAsync(request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.CreateOrder);

        orders.MapPost("/estimate-pickup-date", async (EstimatePickupDateRequest request, IOrderService service, CancellationToken ct)
            => Results.Ok(await service.EstimatePickupDateAsync(request, ct)))
            .RequireAuthorization(Policies.CreateOrder);

        orders.MapPost("/", async (CreateOrderRequest request, IOrderService service, CancellationToken ct) =>
        {
            var res = await service.CreateAsync(request, ct);
            return res.IsSuccess
                ? Results.Created($"/api/orders/{res.Value.Id}", res.Value)
                : res.ToHttpResult();
        }).RequireAuthorization(Policies.CreateOrder);

        orders.MapPut("/{orderId:guid}/items/{itemId:guid}/inspection", async (
            Guid orderId,
            Guid itemId,
            UpdateOrderItemInspectionRequest request,
            IOrderService service,
            CancellationToken ct)
            => (await service.UpdateInspectionAsync(orderId, itemId, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.CreateOrder);

        orders.MapPost("/{orderId:guid}/items/{itemId:guid}/photos", async (
            Guid orderId,
            Guid itemId,
            AddItemPhotoRequest request,
            IOrderService service,
            CancellationToken ct)
            => (await service.AddItemPhotoAsync(orderId, itemId, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.CreateOrder);

        orders.MapPost("/{id:guid}/pickup", async (Guid id, PickupOrderRequest request, IOrderService service, CancellationToken ct)
            => (await service.PickupAsync(id, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.CreateOrder);

        orders.MapPost("/{id:guid}/cancel", async (Guid id, CancelOrderRequest request, IOrderService service, CancellationToken ct)
            => (await service.CancelAsync(id, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ExceptionalDiscount);

        orders.MapPost("/{id:guid}/claims", async (Guid id, CreateClaimRequest request, IOrderService service, CancellationToken ct)
            => (await service.OpenClaimAsync(id, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.CreateOrder);

        orders.MapPut("/claims/{claimId:guid}/resolve", async (Guid claimId, ResolveClaimRequest request, IOrderService service, CancellationToken ct)
            => (await service.ResolveClaimAsync(claimId, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageEmployees);

        var prod = app.MapGroup("/api/production").WithTags("Production");

        prod.MapGet("/queue", async (
            [FromQuery] ItemStatus? status,
            [FromQuery] string? serviceCode,
            IOrderService service,
            CancellationToken ct)
            => Results.Ok(await service.GetProductionQueueAsync(status, serviceCode, ct)))
            .RequireAuthorization(Policies.ChangeItemStatus);

        prod.MapPost("/items/{itemId:guid}/status", async (
            Guid itemId,
            AdvanceItemStatusRequest request,
            IOrderService service,
            CancellationToken ct)
            => (await service.AdvanceItemStatusAsync(itemId, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);

        prod.MapPost("/scan", async (QrScanRequest request, IOrderService service, CancellationToken ct)
            => (await service.ScanQrAsync(request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);

        prod.MapGet("/items/{qrCode}/qr.svg", (string qrCode, IQrCodeService qrService) =>
        {
            var svg = qrService.GenerateSvg(qrCode);
            return Results.Content(svg, "image/svg+xml");
        }).RequireAuthorization(Policies.OperationalDashboard);

        var storage = app.MapGroup("/api/storage").WithTags("Storage");

        storage.MapGet("/locations", async (
            [FromQuery] bool? occupiedOnly,
            [FromQuery] string? search,
            IOrderService service,
            CancellationToken ct)
            => Results.Ok(await service.GetStorageLocationsAsync(occupiedOnly, search, ct)))
            .RequireAuthorization(Policies.ChangeItemStatus);

        storage.MapPost("/locations", async (CreateStorageLocationRequest request, IOrderService service, CancellationToken ct)
            => (await service.CreateStorageLocationAsync(request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);

        storage.MapPost("/locations/bulk", async (BulkCreateStorageLocationsRequest request, IOrderService service, CancellationToken ct)
            => (await service.BulkCreateStorageLocationsAsync(request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);

        storage.MapPost("/locations/{locationId:guid}/release", async (Guid locationId, IOrderService service, CancellationToken ct)
            => (await service.ReleaseStorageLocationAsync(locationId, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);

        storage.MapGet("/unassigned-items", async ([FromQuery] string? search, IOrderService service, CancellationToken ct)
            => Results.Ok(await service.GetUnassignedStorageItemsAsync(search, ct)))
            .RequireAuthorization(Policies.ChangeItemStatus);

        storage.MapPost("/items/{itemId:guid}/assign", async (Guid itemId, AssignStorageRequest request, IOrderService service, CancellationToken ct)
            => (await service.AssignStorageAsync(itemId, request, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);

        storage.MapPost("/items/{itemId:guid}/auto-assign", async (Guid itemId, IOrderService service, CancellationToken ct)
            => (await service.AutoAssignStorageAsync(itemId, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ChangeItemStatus);
    }
}
