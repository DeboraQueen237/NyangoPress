using Microsoft.Extensions.Logging;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Canal in-app : crée une notification dans le centre de notifications de l'employé
/// (enregistrée avec le statut du message, même SaveChanges de l'OutboxProcessor),
/// puis la pousse en temps réel (SignalR) si l'employé a l'application ouverte.
/// </summary>
public sealed class InAppChannel(AppDbContext db, IInAppPushNotifier realtime, ILogger<InAppChannel> logger) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.InApp;

    public async Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        if (message.UserId is not { } userId)
            return ChannelSendResult.Permanent("Destinataire in-app sans UserId.");

        var notification = new InAppNotification
        {
            UserId = userId,
            BranchId = message.BranchId,
            Title = NotificationRules.Truncate(message.Subject ?? message.TemplateKey, 200)!,
            Body = NotificationRules.Truncate(message.Body, 1000)!
        };
        db.Set<InAppNotification>().Add(notification);

        try
        {
            await realtime.NotifyUserAsync(userId, new InAppNotificationDto(
                notification.Id, notification.Title, notification.Body, notification.Link, false, DateTimeOffset.UtcNow), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Le temps réel est un plus : la notification reste dans la cloche même si l'envoi direct échoue.
            logger.LogWarning(ex, "Diffusion temps réel impossible pour l'utilisateur {UserId}.", userId);
        }

        return ChannelSendResult.Success(delivered: true);
    }
}
