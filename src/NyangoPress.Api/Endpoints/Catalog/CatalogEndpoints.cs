using NyangoPress.Api.Common;
using NyangoPress.Application.Common;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Shared.Catalog;

namespace NyangoPress.Api.Endpoints.Catalog;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/public/catalog", async (CatalogService catalog, CancellationToken ct) =>
                Results.Ok(await catalog.GetBundleAsync(activeOnly: true, ct)))
            .WithTags("Public")
            .AllowAnonymous()
            .RequireRateLimiting("public");

        var group = app.MapGroup("/api/catalog")
            .WithTags("Catalogue & Tarifs");

        group.MapGet("/", async (bool? activeOnly, CatalogService catalog, CancellationToken ct) =>
                Results.Ok(await catalog.GetBundleAsync(activeOnly ?? false, ct)))
            .RequireAuthorization(Policies.CreateOrder);

        group.MapPost("/recognize-garment", async (RecognizeGarmentRequest request, GarmentRecognitionService recognizer, CancellationToken ct) =>
                Results.Ok(await recognizer.RecognizeAsync(request, ct)))
            .RequireAuthorization(Policies.CreateOrder);

        group.MapPost("/garments", async (UpsertCatalogGarmentRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SaveGarmentAsync(null, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPut("/garments/{id:guid}", async (Guid id, UpsertCatalogGarmentRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SaveGarmentAsync(id, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPost("/services", async (UpsertCatalogServiceRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SaveServiceAsync(null, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPut("/services/{id:guid}", async (Guid id, UpsertCatalogServiceRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SaveServiceAsync(id, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPut("/prices", async (UpsertCatalogPriceRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SavePriceAsync(req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPost("/promotions", async (UpsertCatalogPromotionRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SavePromotionAsync(null, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPut("/promotions/{id:guid}", async (Guid id, UpsertCatalogPromotionRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SavePromotionAsync(id, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPost("/surcharges", async (UpsertCatalogSurchargeRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SaveSurchargeAsync(null, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        group.MapPut("/surcharges/{id:guid}", async (Guid id, UpsertCatalogSurchargeRequest req, CatalogService catalog, CancellationToken ct) =>
                (await catalog.SaveSurchargeAsync(id, req, ct)).ToHttpResult())
            .RequireAuthorization(Policies.ManageCatalog);

        return app;
    }
}
