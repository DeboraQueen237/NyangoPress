using NyangoPress.Application.Common;
using NyangoPress.Application.Forecasting;

namespace NyangoPress.Api.Endpoints.Forecasting;

/// <summary>Prévision d'affluence (retraits attendus par jour). Droits : ManageStock (Admin, Manager).</summary>
public static class ForecastEndpoints
{
    public static WebApplication MapForecasts(this WebApplication app)
    {
        app.MapGet("/api/forecast/affluence", async (int? days, IAffluenceForecastService forecast, CancellationToken ct)
                => Results.Ok(await forecast.ForecastAsync(Math.Clamp(days ?? 14, 1, 60), ct)))
            .WithTags("Prévisions")
            .RequireAuthorization(Policies.ManageStock)
            .WithSummary("Affluence prévue sur N jours (14 par défaut, 60 maximum).");

        return app;
    }
}
