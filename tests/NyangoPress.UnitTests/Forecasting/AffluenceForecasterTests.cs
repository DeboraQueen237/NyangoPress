using NyangoPress.Infrastructure.Forecasting;
using Xunit;

namespace NyangoPress.UnitTests.Forecasting;

public class AffluenceForecasterTests
{
    private static readonly DateOnly Dimanche = new(2026, 11, 29);

    /// <summary>4 retraits chaque lundi pendant 8 semaines.</summary>
    private static List<DateOnly> QuatreParLundi()
        => Enumerable.Range(0, 8)
            .SelectMany(w => Enumerable.Repeat(Dimanche.AddDays(-6 - 7 * w), 4))
            .ToList();

    [Fact]
    public void Moyenne_par_jour_de_semaine()
    {
        var result = AffluenceForecaster.Forecast(QuatreParLundi(), new Dictionary<DateOnly, int>(), Dimanche, 7);

        Assert.Equal(7, result.Days.Count);
        var lundi = result.Days.Single(d => d.Date == Dimanche.AddDays(1));
        Assert.Equal(4, lundi.Expected);
        Assert.Equal("Normal", lundi.Level);
        var mardi = result.Days.Single(d => d.Date == Dimanche.AddDays(2));
        Assert.Equal(0, mardi.Expected);
        Assert.Equal("Calme", mardi.Level);
    }

    [Fact]
    public void Les_retraits_programmes_relevent_la_prevision()
    {
        var scheduled = new Dictionary<DateOnly, int> { [Dimanche.AddDays(2)] = 6 };
        var result = AffluenceForecaster.Forecast(QuatreParLundi(), scheduled, Dimanche, 7);

        var mardi = result.Days.Single(d => d.Date == Dimanche.AddDays(2));
        Assert.Equal(6, mardi.Expected);
        Assert.Equal(6, mardi.Scheduled);
        Assert.Equal("Chargé", mardi.Level);
    }

    [Fact]
    public void Sans_historique_tout_est_calme()
    {
        var result = AffluenceForecaster.Forecast([], new Dictionary<DateOnly, int>(), Dimanche, 3);

        Assert.Equal(0, result.HistoryDays);
        Assert.All(result.Days, d => Assert.Equal(0, d.Expected));
    }

    [Fact]
    public void Le_nombre_de_jours_est_borne()
        => Assert.Equal(60, AffluenceForecaster.Forecast([], new Dictionary<DateOnly, int>(), Dimanche, 500).Days.Count);
}
