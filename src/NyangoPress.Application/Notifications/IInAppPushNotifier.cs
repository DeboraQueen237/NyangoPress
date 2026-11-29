namespace NyangoPress.Application.Notifications;

/// <summary>
/// Pousse une notification in-app en temps réel vers l'écran de l'employé (SignalR, implémenté dans l'Api).
/// Sans écran connecté, rien n'est perdu : la notification reste dans le centre de notifications.
/// </summary>
public interface IInAppPushNotifier
{
    Task NotifyUserAsync(Guid userId, InAppNotificationDto notification, CancellationToken ct = default);
}

public sealed record InAppNotificationDto(
    Guid Id, string Title, string Body, string? Link, bool IsRead, DateTimeOffset CreatedAt);

/// <summary>Par défaut (tests, jobs sans Api) : pas de temps réel.</summary>
public sealed class NoInAppPushNotifier : IInAppPushNotifier
{
    public Task NotifyUserAsync(Guid userId, InAppNotificationDto notification, CancellationToken ct = default) => Task.CompletedTask;
}
