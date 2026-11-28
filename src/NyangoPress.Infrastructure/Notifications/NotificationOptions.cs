namespace NyangoPress.Infrastructure.Notifications;

/// <summary>Section "Smtp" de la configuration. Valeurs par défaut = Mailpit du docker-compose.</summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    /// <summary>None, StartTls, SslOnConnect ou Auto.</summary>
    public string Security { get; set; } = "None";
    /// <summary>Laisser vide pour Mailpit. Mot de passe dans User Secrets, jamais dans Git.</summary>
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@nyangopress.local";
    public string FromName { get; set; } = "NyangoPress";
}

/// <summary>Règles fixes du moteur d'envoi.</summary>
public static class NotificationRules
{
    public const string DefaultLanguage = "fr";

    /// <summary>Attente avant chaque nouvelle tentative : 1 min, 5 min, puis 30 min.</summary>
    public static readonly int[] RetryDelaysMinutes = [1, 5, 30];

    /// <summary>1 tentative initiale + 3 nouvelles tentatives, puis canal de secours.</summary>
    public static int MaxAttempts => RetryDelaysMinutes.Length + 1;

    /// <summary>Nombre maximum de messages traités par passage de l'OutboxProcessor.</summary>
    public const int BatchSize = 50;

    /// <summary>Durée de réservation d'un message en cours d'envoi (si le serveur s'arrête, il repart après).</summary>
    public static readonly TimeSpan SendingLease = TimeSpan.FromMinutes(5);

    public static string NormalizeLanguage(string? language)
    {
        var lang = (language ?? DefaultLanguage).Trim().ToLowerInvariant();
        if (lang.Length > 2) lang = lang[..2];
        return lang is "fr" or "en" ? lang : DefaultLanguage;
    }

    public static string? Truncate(string? value, int max)
        => value is null || value.Length <= max ? value : value[..max];
}

/// <summary>
/// Section "Sms" : Africa's Talking. Username et ApiKey dans les User Secrets, jamais dans Git.
/// Username = "sandbox" → API de test (messages visibles dans le simulateur, aucun vrai SMS).
/// ApiKey vide → le canal SMS reste factice (logs uniquement).
/// </summary>
public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public string Username { get; set; } = "sandbox";
    public string? ApiKey { get; set; }
    /// <summary>Nom d'expéditeur (sender ID) approuvé par Africa's Talking. Vide en sandbox.</summary>
    public string? SenderId { get; set; }
    /// <summary>Jeton secret attendu dans l'URL du webhook d'accusés de réception (?token=...).</summary>
    public string? WebhookToken { get; set; }

    public bool IsSandbox => string.Equals(Username, "sandbox", StringComparison.OrdinalIgnoreCase);
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Username);

    public string Endpoint => IsSandbox
        ? "https://api.sandbox.africastalking.com/version1/messaging"
        : "https://api.africastalking.com/version1/messaging";
}
