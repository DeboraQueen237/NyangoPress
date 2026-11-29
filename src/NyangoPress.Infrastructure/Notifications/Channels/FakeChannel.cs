using Microsoft.Extensions.Logging;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Canal factice : écrit dans les logs et répond « envoyé ».
/// Utilisé pour WhatsApp et SMS tant que les vrais fournisseurs ne sont pas branchés (J3).
/// On ne logge pas le texte : il peut contenir un mot de passe temporaire ou un code de livraison.
/// </summary>
public sealed class FakeChannel(NotificationChannel channel, ILogger logger) : INotificationChannelSender
{
    public NotificationChannel Channel => channel;

    public Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        logger.LogInformation(
            "[FAKE {Channel}] Message {MessageId} ({TemplateKey}) « envoyé » à {Recipient} ({Length} caractères).",
            channel, message.Id, message.TemplateKey, Mask(message.RecipientAddress), message.Body.Length);

        return Task.FromResult(ChannelSendResult.Success($"fake-{Guid.NewGuid():N}"));
    }

    private static string Mask(string address)
        => address.Length <= 4 ? "****" : new string('*', address.Length - 4) + address[^4..];
}
