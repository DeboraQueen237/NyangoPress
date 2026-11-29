using System.Globalization;
using NyangoPress.Application.Forecasting;

namespace NyangoPress.Infrastructure.Forecasting;

/// <summary>
/// Calcul pur (testé) : moyennes saisonnières simples, explicables au manager.
/// 1. Moyenne des visites par jour de semaine sur les 8 dernières semaines.
/// 2. Facteur du mois = moyenne journalière du même mois l'an dernier / moyenne journalière annuelle (si assez d'historique).
/// 3. Prévu = max(moyenne × facteur, retraits déjà programmés).
/// </summary>
public static class AffluenceForecaster
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static AffluenceForecastDto Forecast(IReadOnlyCollection<DateOnly> visits, IReadOnlyDictionary<DateOnly, int> scheduled,
        DateOnly today, int days)
    {
        days = Math.Clamp(days, 1, 60);
        var perDay = visits.GroupBy(d => d).ToDictionary(g => g.Key, g => g.Count());
        var historyDays = visits.Count == 0 ? 0 : today.DayNumber - visits.Min().DayNumber;

        // 1. Moyenne par jour de semaine (8 semaines glissantes, jours sans visite comptés à 0).
        var weekdayAverage = new Dictionary<DayOfWeek, double>();
        foreach (DayOfWeek dow in Enum.GetValues<DayOfWeek>())
        {
            var samples = Enumerable.Range(1, 56)
                .Select(i => today.AddDays(-i))
                .Where(d => d.DayOfWeek == dow && today.DayNumber - d.DayNumber <= Math.Max(historyDays, 0))
                .Select(d => perDay.GetValueOrDefault(d))
                .ToList();
            weekdayAverage[dow] = samples.Count == 0 ? 0 : samples.Average();
        }

        // 2. Facteur saisonnier par mois (seulement avec au moins un an d'historique).
        var yearStart = today.AddDays(-365);
        var lastYear = visits.Where(d => d > yearStart && d <= today).ToList();
        var dailyMean = lastYear.Count / 365.0;
        double MonthFactor(int month)
        {
            if (historyDays < 365 || dailyMean <= 0) return 1.0;
            var monthDays = Enumerable.Range(0, 365).Select(i => yearStart.AddDays(i + 1)).Count(d => d.Month == month);
            if (monthDays == 0) return 1.0;
            var monthMean = lastYear.Count(d => d.Month == month) / (double)monthDays;
            return Math.Clamp(monthMean / dailyMean, 0.5, 2.0);
        }

        var forecast = Enumerable.Range(1, days).Select(i =>
        {
            var date = today.AddDays(i);
            var expected = (int)Math.Round(weekdayAverage[date.DayOfWeek] * MonthFactor(date.Month), MidpointRounding.AwayFromZero);
            var planned = scheduled.GetValueOrDefault(date);
            var value = Math.Max(expected, planned);
            return new AffluenceDayDto(date, Fr.DateTimeFormat.GetDayName(date.DayOfWeek), value, planned, Level(value, weekdayAverage.Values));
        }).ToList();

        var method = historyDays >= 365
            ? "Moyenne des 8 dernières semaines par jour de semaine, ajustée par la saisonnalité du mois (an dernier)."
            : "Moyenne des 8 dernières semaines par jour de semaine (moins d'un an d'historique : pas d'ajustement saisonnier).";
        return new AffluenceForecastDto(Math.Max(historyDays, 0), method, forecast);
    }

    /// <summary>Calme sous 70 % de la moyenne hebdomadaire, chargé au-dessus de 130 %.</summary>
    private static string Level(int value, IEnumerable<double> weekdayAverages)
    {
        var mean = weekdayAverages.Where(v => v > 0).DefaultIfEmpty(0).Average();
        if (mean <= 0) return value > 0 ? "Normal" : "Calme";
        var ratio = value / mean;
        return ratio < 0.7 ? "Calme" : ratio > 1.3 ? "Chargé" : "Normal";
    }
}
