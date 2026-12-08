using NyangoPress.Application.Common;
using NyangoPress.Application.Notifications;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Bus d'événements temps réel 100 % natif C# (zéro SignalR / zéro WebSocket).
/// Diffuse instantanément les événements métier vers les écrans WPF et la zone de notification Windows.
/// </summary>
public sealed class DesktopEventBus : IRealtimeNotifier, IInAppPushNotifier
{
    public event Action<string, string, string>? ToastRequested;
    public event Action? DataChanged;

    public Task NotifyOrderUpdatedAsync(Guid orderId, string ticketNumber, CancellationToken ct = default)
    {
        ToastRequested?.Invoke("Commande mise à jour", $"Ticket {ticketNumber} actualisé.", "info");
        DataChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task NotifyProductionItemChangedAsync(Guid orderId, Guid itemId, string newStatus, CancellationToken ct = default)
    {
        DataChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task NotifyDriverLocationAsync(
        Guid driverId,
        string driverName,
        Guid? deliveryOrderId,
        string? ticketNumber,
        double latitude,
        double longitude,
        DateTimeOffset recordedAt,
        CancellationToken ct = default)
    {
        DataChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task NotifyDeliveryStatusChangedAsync(Guid deliveryOrderId, string ticketNumber, string status, CancellationToken ct = default)
    {
        ToastRequested?.Invoke("Suivi livraison", $"Ticket {ticketNumber} → {status}", "info");
        DataChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task NotifyUserAsync(Guid userId, InAppNotificationDto notification, CancellationToken ct = default)
    {
        ToastRequested?.Invoke(notification.Title, notification.Body, "info");
        DataChanged?.Invoke();
        return Task.CompletedTask;
    }
}
