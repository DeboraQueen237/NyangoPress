namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Options pour l'API WhatsApp Business Cloud (Meta Graph API).
/// À renseigner dans User Secrets uniquement.
/// </summary>
public sealed class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    /// <summary>Numéro d'identification du numéro WhatsApp Business de Meta (Phone Number ID).</summary>
    public string? PhoneNumberId { get; set; }

    /// <summary>Jeton d'accès permanent ou temporaire Graph API (Bearer token).</summary>
    public string? AccessToken { get; set; }

    /// <summary>Version de l'API Graph (par exemple v21.0).</summary>
    public string ApiVersion { get; set; } = "v21.0";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(PhoneNumberId) && !string.IsNullOrWhiteSpace(AccessToken);

    public string Endpoint => $"https://graph.facebook.com/{ApiVersion}/{PhoneNumberId}/messages";
}
