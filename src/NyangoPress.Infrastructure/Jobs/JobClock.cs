using Microsoft.Extensions.Options;

namespace NyangoPress.Infrastructure.Jobs;

/// <summary>Date et fuseau locaux des tâches planifiées.</summary>
public sealed class JobClock(IOptions<JobsOptions> options)
{
    public TimeZoneInfo Zone { get; } = Resolve(options.Value.TimeZone);

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime);

    public DateOnly LocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    public static TimeZoneInfo Resolve(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id) ? "Africa/Douala" : id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // Cameroun : UTC+1 toute l'année, sans heure d'été.
            return TimeZoneInfo.CreateCustomTimeZone("UTC+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1");
        }
    }
}
