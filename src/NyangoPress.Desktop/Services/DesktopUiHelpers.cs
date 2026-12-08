using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NyangoPress.Shared.Delivery;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Contrat implémenté par chaque écran WPF natif pour recharger ses données de façon asynchrone.
/// </summary>
public interface IRefreshableView
{
    Task RefreshAsync();
}

/// <summary>
/// Passerelle entre les écrans métier WPF et le Shell principal (navigation, notifications toast,
/// formatage monétaire FCFA en decimal, libellés français des statuts et exécution asynchrone sécurisée).
/// </summary>
public static class DesktopUi
{
    private static readonly CultureInfo FrCulture = CultureInfo.GetCultureInfo("fr-FR");

    public static Action<string>? NavigateRequested { get; set; }
    public static Action<string, string, string>? ToastRequested { get; set; }
    public static Action? ThemeToggled { get; set; }
    public static Action? LogoutRequested { get; set; }
    public static Action? LoginSucceeded { get; set; }

    public static DesktopAppHost Host
        => App.AppHost ?? throw new InvalidOperationException("L'hôte NyangoPress Desktop n'est pas initialisé.");

    public static void Navigate(string route) => NavigateRequested?.Invoke(route);

    public static void ShowToast(string title, string message, string level = "info")
        => ToastRequested?.Invoke(title, message, level);

    public static string FormatFcfa(decimal amount)
        => string.Format(FrCulture, "{0:N0} FCFA", amount);

    public static string OrderStatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Received => "Reçue",
        OrderStatus.InProgress => "En traitement",
        OrderStatus.PartiallyReady => "Part. prête",
        OrderStatus.Ready => "Prête",
        OrderStatus.Delivered => "Livrée / Retirée",
        OrderStatus.PartiallyUnclaimed => "Part. non réclamée",
        OrderStatus.Unclaimed => "Non réclamée",
        OrderStatus.Cancelled => "Annulée",
        _ => status.ToString()
    };

    public static string ItemStatusLabel(ItemStatus status) => status switch
    {
        ItemStatus.Received => "Reçu",
        ItemStatus.Sorted => "Trié",
        ItemStatus.InTreatment => "En traitement",
        ItemStatus.QualityCheck => "Contrôle qualité",
        ItemStatus.Ready => "Prêt / Rangé",
        ItemStatus.Delivered => "Livré",
        ItemStatus.Unclaimed => "Non réclamé",
        ItemStatus.Auctioned => "Enchères",
        ItemStatus.Cancelled => "Annulé",
        _ => status.ToString()
    };

    public static string DeliveryStatusLabel(DeliveryStatus status) => status switch
    {
        DeliveryStatus.Pending => "En attente",
        DeliveryStatus.Assigned => "Livreur affecté",
        DeliveryStatus.EnRoute => "En route",
        DeliveryStatus.Arrived => "Arrivé",
        DeliveryStatus.NearDestination => "À proximité",
        DeliveryStatus.Delivered => "Livré (OTP validé)",
        DeliveryStatus.Failed => "Échec",
        DeliveryStatus.Cancelled => "Annulé",
        _ => status.ToString()
    };

    public static System.Windows.Media.Brush StatusBrush(OrderStatus status) => status switch
    {
        OrderStatus.Ready => new SolidColorBrush(System.Windows.Media.Color.FromRgb(21, 128, 61)),
        OrderStatus.Delivered => new SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 148, 136)),
        OrderStatus.InProgress or OrderStatus.PartiallyReady => new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 83, 9)),
        OrderStatus.Cancelled => new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38)),
        _ => new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 64, 175))
    };

    public static async Task RunSafeAsync(Func<Task> action, string context, System.Windows.Controls.Button? triggerButton = null)
    {
        if (triggerButton is not null) triggerButton.IsEnabled = false;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Opération annulée volontairement
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError(context, ex);
            ShowToast("Erreur", $"{ex.Message}", "error");
        }
        finally
        {
            if (triggerButton is not null) triggerButton.IsEnabled = true;
        }
    }
}
