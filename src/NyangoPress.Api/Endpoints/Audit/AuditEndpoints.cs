using NyangoPress.Api.Common;
using NyangoPress.Application.Audit;
using NyangoPress.Application.Common;

namespace NyangoPress.Api.Endpoints.Audit;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/audit")
            .WithTags("Audit")
            .RequireAuthorization(Policies.AdminOnly);

        group.MapGet("/", async ([AsParameters] AuditQuery query, AuditQueryService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(query, ct)));

        group.MapGet("/actions", async (AuditQueryService service, CancellationToken ct) =>
            Results.Ok(await service.ActionsAsync(ct)));

        group.MapGet("/export", async Task<IResult> ([AsParameters] AuditQuery query, AuditQueryService service, HttpContext http, CancellationToken ct) =>
        {
            var file = await service.ExportCsvAsync(query, ct);
            if (file.Truncated)
            {
                http.Response.Headers["X-Export-Truncated"] = "true";
            }

            return Results.File(file.Content, "text/csv; charset=utf-8", file.FileName);
        });

        group.MapGet("/{id:guid}", async (Guid id, AuditQueryService service, CancellationToken ct) =>
            (await service.GetAsync(id, ct)).ToHttpResult());

        return app;
    }
}
