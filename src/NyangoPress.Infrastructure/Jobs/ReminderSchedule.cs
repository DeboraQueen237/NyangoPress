namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Calculs de calendrier des rappels, sans base de données (testés unitairement).
/// Les dates sont des dates locales (fuseau de JobsOptions.TimeZone).
/// </summary>
public static class ReminderSchedule
{
    /// <summary>
    /// Rappel de retrait à envoyer aujourd'hui, ou null.
    /// Aucun rappel le jour même où la commande devient prête (le message « prête » suffit).
    /// </summary>
    public static int? PickupDaysLeft(DateOnly readyDate, DateOnly today, int freeStorageDays, IReadOnlyCollection<int> daysLeftSteps)
    {
        if (today <= readyDate) return null;
        var deadline = readyDate.AddDays(freeStorageDays);
        var left = deadline.DayNumber - today.DayNumber;
        return daysLeftSteps.Contains(left) ? left : null;
    }

    public enum AbandonmentKind { None, Reminder, FinalNotice }

    /// <summary>
    /// Relance d'abandon correspondant au nombre de jours écoulés.
    /// On renvoie seulement l'étape la plus avancée atteinte : si la tâche n'a pas tourné pendant quelques jours,
    /// le client reçoit un seul message, pas toutes les relances en retard d'un coup.
    /// L'étape sert d'identifiant anti-doublon (chaque étape n'est envoyée qu'une fois).
    /// </summary>
    public static (AbandonmentKind Kind, int Step) AbandonmentStep(DateOnly readyDate, DateOnly today,
        IReadOnlyCollection<int> reminderDays, int finalNoticeDay)
    {
        var days = today.DayNumber - readyDate.DayNumber;
        if (days >= finalNoticeDay)
            return (AbandonmentKind.FinalNotice, finalNoticeDay);

        var reached = reminderDays.Where(d => days >= d).DefaultIfEmpty(0).Max();
        return reached > 0 ? (AbandonmentKind.Reminder, reached) : (AbandonmentKind.None, 0);
    }

    /// <summary>Numéro au format E.164 pour SMS/WhatsApp : « +2376... ». Null si inexploitable.</summary>
    public static string? ToE164(string? phone, string defaultCountryCode)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var trimmed = phone.Trim();
        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 0) return null;

        if (trimmed.StartsWith('+')) return digits.Length is >= 8 and <= 15 ? "+" + digits : null;
        if (digits.StartsWith("00")) digits = digits[2..];
        else if (digits.Length <= 9) digits = defaultCountryCode + digits.TrimStart('0');

        return digits.Length is >= 8 and <= 15 ? "+" + digits : null;
    }
}
