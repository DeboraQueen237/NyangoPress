using Microsoft.AspNetCore.SignalR;
using NyangoPress.Application.Notifications;

namespace NyangoPress.Api.Hubs;

/// <summary>Envoie la notification à toutes les fenêtres ouvertes de l'employé.</summary>
public sealed class SignalRInAppPushNotifier(IHubContext<NotificationsHub> hub) : IInAppPushNotifier
{
    public Task NotifyUserAsync(Guid userId, InAppNotificationDto notification, CancellationToken ct = default)
        => hub.Clients.Group(NotificationsHub.UserGroup(userId)).SendAsync(NotificationsHub.NotificationEvent, notification, ct);
}
