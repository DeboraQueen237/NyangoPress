using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Forecasting;
using NyangoPress.Domain.Orders;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Forecasting;

/// <summary>
/// Lit les retraits réels (PickedUpAt) des 13 derniers mois et les retraits programmés à venir
/// (commandes prêtes ou en cours, PromisedAt), puis délègue le calcul à AffluenceForecaster.
/// </summary>
public sealed class AffluenceForecastService(AppDbContext db, JobClock clock) : IAffluenceForecastService
{
    public async Task<AffluenceForecastDto> ForecastAsync(int days = 14, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var since = now.AddDays(-400);
        var until = now.AddDays(Math.Clamp(days, 1, 60) + 1);

        var pickups = await db.Set<Order>().AsNoTracking()
            .Where(o => o.PickedUpAt != null && o.PickedUpAt >= since)
            .Select(o => o.PickedUpAt!.Value)
            .ToListAsync(ct);

        var upcoming = await db.Set<Order>().AsNoTracking()
            .Where(o => o.PickedUpAt == null && o.PromisedAt >= now && o.PromisedAt <= until
                        && o.CancelledAt == null && o.Status != OrderStatus.Delivered)
            .Select(o => o.PromisedAt)
            .ToListAsync(ct);

        var visits = pickups.Select(clock.LocalDate).ToList();
        var scheduled = upcoming.Select(clock.LocalDate).GroupBy(d => d).ToDictionary(g => g.Key, g => g.Count());

        return AffluenceForecaster.Forecast(visits, scheduled, clock.Today, days);
    }
}
