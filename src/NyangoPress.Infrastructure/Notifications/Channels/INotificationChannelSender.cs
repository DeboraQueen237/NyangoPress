using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>Un canal d'envoi (e-mail, WhatsApp, SMS, in-app). Appelé uniquement par l'OutboxProcessor.</summary>
public interface INotificationChannelSender
{
    NotificationChannel Channel { get; }

    /// <summary>Envoie un message déjà rendu. Ne doit pas lever d'exception pour une erreur fournisseur : retourner un échec.</summary>
    Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct);
}

/// <param name="IsPermanentFailure">Vrai si réessayer ne servira à rien (adresse invalide, numéro inexistant...).</param>
/// <param name="IsDelivered">Vrai si la remise est immédiatement confirmée (in-app).</param>
public sealed record ChannelSendResult(
    bool Succeeded,
    string? ProviderMessageId = null,
    string? Error = null,
    bool IsPermanentFailure = false,
    string? ProviderResponse = null,
    bool IsDelivered = false)
{
    public static ChannelSendResult Success(string? providerMessageId = null, bool delivered = false)
        => new(true, providerMessageId, IsDelivered: delivered);

    public static ChannelSendResult Transient(string error) => new(false, Error: error);

    public static ChannelSendResult Permanent(string error) => new(false, Error: error, IsPermanentFailure: true);
}
