using NyangoPress.Api.Endpoints.Audit;
using NyangoPress.Api.Modules;
using NyangoPress.Application.Audit;
using NyangoPress.Application.Settings;

namespace NyangoPress.Api.Endpoints.Settings;

/// <summary>Paramètres de l'entreprise et consultation du journal d'audit (Dev 1). Les validateurs sont déjà enregistrés par IdentityModule.</summary>
public sealed class SettingsModule : IModule
{
    public int Order => 30;

    public void AddServices(WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services.AddScoped<SettingsService>();
        services.AddScoped<ISettingsService>(sp => sp.GetRequiredService<SettingsService>());
        services.AddScoped<AuditQueryService>();
    }

    public void MapEndpoints(WebApplication app)
    {
        app.MapSettingsEndpoints();
        app.MapPublicCompanyEndpoints();
        app.MapAuditEndpoints();
    }
}
