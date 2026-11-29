using NyangoPress.Api.Common;
using NyangoPress.Application.Common;
using NyangoPress.Application.Settings;

namespace NyangoPress.Api.Endpoints.Settings;

public static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings")
            .WithTags("Paramètres")
            .RequireAuthorization(Policies.AdminOnly);

        group.MapGet("/", async (SettingsService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        group.MapPut("/", async (UpdateSettingsRequest request, SettingsService service, CancellationToken ct) =>
                (await service.UpdateAsync(request, ct)).ToHttpResult())
            .WithValidation<UpdateSettingsRequest>();

        // Jeton Bearer (pas de cookie) : la protection anti-CSRF des formulaires n'est pas nécessaire.
        group.MapPost("/logo", async Task<IResult> (IFormFile file, SettingsService service, CancellationToken ct) =>
            {
                await using var stream = file.OpenReadStream();
                return (await service.SetLogoAsync(stream, file.ContentType, ct)).ToHttpResult();
            })
            .DisableAntiforgery();

        return app;
    }

    /// <summary>Infos publiques de l'entreprise (nom, contact, logo) pour le portail client et la page de connexion : 30 appels par minute et par IP.</summary>
    public static IEndpointRouteBuilder MapPublicCompanyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public")
            .WithTags("Public")
            .AllowAnonymous()
            .RequireRateLimiting("public");

        group.MapGet("/company", async (SettingsService service, CancellationToken ct) =>
            Results.Ok(await service.GetPublicInfoAsync(ct)));

        group.MapGet("/logo", async Task<IResult> (SettingsService service, CancellationToken ct) =>
        {
            var result = await service.OpenLogoAsync(ct);
            return result.IsFailure
                ? result.Error.ToProblem()
                : Results.Stream(result.Value.Content, result.Value.ContentType);
        });

        return app;
    }
}
