using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Canal in-app : crée une notification dans le centre de notifications de l'employé.
/// Enregistrée en même temps que le statut du message (même SaveChanges de l'OutboxProcessor).
/// La diffusion temps réel par SignalR arrive en J4.
/// </summary>
public sealed class InAppChannel(AppDbContext db) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.InApp;

    public Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        if (message.UserId is not { } userId)
            return Task.FromResult(ChannelSendResult.Permanent("Destinataire in-app sans UserId."));

        db.Set<InAppNotification>().Add(new InAppNotification
        {
            UserId = userId,
            BranchId = message.BranchId,
            Title = NotificationRules.Truncate(message.Subject ?? message.TemplateKey, 200)!,
            Body = NotificationRules.Truncate(message.Body, 1000)!
        });

        return Task.FromResult(ChannelSendResult.Success(delivered: true));
    }
}
