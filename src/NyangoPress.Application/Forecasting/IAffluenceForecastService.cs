namespace NyangoPress.Application.Forecasting;

/// <summary>Prévision d'affluence (INN, J6) : combien de clients attendre en agence les prochains jours.</summary>
public interface IAffluenceForecastService
{
    Task<AffluenceForecastDto> ForecastAsync(int days = 14, CancellationToken ct = default);
}

/// <param name="HistoryDays">Nombre de jours d'historique réellement disponibles.</param>
public sealed record AffluenceForecastDto(int HistoryDays, string Method, IReadOnlyList<AffluenceDayDto> Days);

/// <param name="Expected">Visites attendues (moyenne du même jour de semaine × facteur du mois).</param>
/// <param name="Scheduled">Retraits déjà prévus ce jour-là (commandes non retirées).</param>
/// <param name="Level">"Calme", "Normal" ou "Chargé".</param>
public sealed record AffluenceDayDto(DateOnly Date, string DayOfWeek, int Expected, int Scheduled, string Level);
