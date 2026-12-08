using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Delivery;
using NyangoPress.Desktop.Services;
using NyangoPress.Shared.Delivery;

namespace NyangoPress.Desktop.Views;

public partial class DeliveryView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record DeliveryRowVm(
        DeliveryOrderDto Source,
        string TicketNumber,
        string CustomerName,
        string ZoneName,
        string DriverLabel,
        string StatusLabel,
        string OtpLabel);

    private DeliveryOrderDto? _selected;

    public DeliveryView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var svc = sp.GetRequiredService<IDeliveryService>();
            var deliveries = await svc.GetDeliveriesAsync();
            var zones = await svc.GetZonesAsync();
            return (deliveries, zones);
        });

        DeliveriesGrid.ItemsSource = data.deliveries.Select(d => new DeliveryRowVm(
            d,
            d.TicketNumber,
            d.CustomerName,
            d.ZoneName,
            string.IsNullOrWhiteSpace(d.DriverName) ? "Non affecté" : d.DriverName,
            DesktopUi.DeliveryStatusLabel(d.Status),
            d.OtpCodeForStaffPreview ?? "-")).ToList();

        ZonesGrid.ItemsSource = data.zones;

        if (_selected is not null)
        {
            var refreshed = data.deliveries.FirstOrDefault(x => x.Id == _selected.Id);
            if (refreshed is not null) BindSelection(refreshed);
        }
    }

    private void OnDeliverySelected(object sender, SelectionChangedEventArgs e)
    {
        if (DeliveriesGrid.SelectedItem is DeliveryRowVm row)
            BindSelection(row.Source);
    }

    private void BindSelection(DeliveryOrderDto d)
    {
        _selected = d;
        DeliveryEmptyHint.Visibility = Visibility.Collapsed;
        DeliveryDetailPanel.Visibility = Visibility.Visible;

        DelTicketText.Text = $"{d.TicketNumber} — {DesktopUi.DeliveryStatusLabel(d.Status)}";
        DelCustomerText.Text = $"{d.CustomerName} ({d.CustomerPhone}) · Zone {d.ZoneName}";
        DelAddressText.Text = $"Adresse : {d.Address} · Frais : {DesktopUi.FormatFcfa(d.DeliveryFeeFcfa)}";
        DriverNameBox.Text = string.IsNullOrWhiteSpace(d.DriverName) ? "Moussa Livreur" : d.DriverName;

        var lat = d.LatestDriverLocation?.Latitude ?? d.DestinationLatitude ?? 4.0511;
        var lon = d.LatestDriverLocation?.Longitude ?? d.DestinationLongitude ?? 9.7679;
        LatBox.Text = lat.ToString("F5", CultureInfo.InvariantCulture);
        LonBox.Text = lon.ToString("F5", CultureInfo.InvariantCulture);
        OtpInputBox.Text = d.OtpCodeForStaffPreview ?? string.Empty;
        OtpHintText.Text = string.IsNullOrWhiteSpace(d.OtpCodeForStaffPreview)
            ? "Saisissez le code OTP communiqué par le client à la remise."
            : $"Code OTP attendu pour cette livraison : {d.OtpCodeForStaffPreview}. La validation expire le lien de suivi.";
    }

    private async void OnAssignDriverClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var driverId = DesktopUi.Host.Session.UserId ?? Guid.CreateVersion7();
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IDeliveryService>().AssignDriverAsync(
                    _selected.Id,
                    new AssignDeliveryRequest(driverId, DriverNameBox.Text.Trim())));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Affectation refusée", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Livreur affecté", $"{DriverNameBox.Text.Trim()} assigné au ticket {_selected.TicketNumber}.", "success");
            await RefreshAsync();
        }, "AssignDriver", AssignDriverBtn);
    }

    private async void OnUpdateStatusClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null || sender is not System.Windows.Controls.Button { Tag: string tag } btn) return;
        if (!Enum.TryParse<DeliveryStatus>(tag, out var target)) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IDeliveryService>().UpdateStatusAsync(
                    _selected.Id,
                    new UpdateDeliveryStatusRequest(target, "Mis à jour depuis Desktop")));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Statut refusé", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Client notifié", $"Livraison {_selected.TicketNumber} → {DesktopUi.DeliveryStatusLabel(target)} (lien GPS envoyé).", "success");
            await RefreshAsync();
        }, "UpdateDeliveryStatus", btn);
    }

    private async void OnBroadcastGpsClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        if (!double.TryParse(LatBox.Text.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
            || !double.TryParse(LonBox.Text.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
        {
            DesktopUi.ShowToast("Coordonnées GPS", "Latitude / Longitude invalides.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IDeliveryService>().BroadcastLocationAsync(
                    new BroadcastLocationRequest(_selected.Id, lat, lon, 12)));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("GPS refusé", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Position GPS actualisée", $"Lat {lat:F5} / Lon {lon:F5} enregistrée dans MySQL.", "success");
            await RefreshAsync();
        }, "BroadcastGps", UpdateGpsBtn);
    }

    private void OnOpenMapClick(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(LatBox.Text.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)) lat = 4.0511;
        if (!double.TryParse(LonBox.Text.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) lon = 9.7679;
        var url = string.Format(CultureInfo.InvariantCulture, "https://www.openstreetmap.org/?mlat={0:F5}&mlon={1:F5}#map=16/{0:F5}/{1:F5}", lat, lon);
        DesktopDocumentHelper.OpenExternal(url);
    }

    private async void OnCompleteDeliveryClick(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IDeliveryService>().CompleteDeliveryAsync(
                    _selected.Id,
                    new CompleteDeliveryRequest(OtpInputBox.Text.Trim(), null, null)));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Validation OTP refusée", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Livraison clôturée !", $"Ticket {_selected.TicketNumber} livré. Le lien de suivi client est désormais expiré.", "success");
            await RefreshAsync();
        }, "CompleteDelivery", CompleteDeliveryBtn);
    }

    private async void OnAddZoneClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ZoneNameBox.Text)) return;
        if (!decimal.TryParse(ZoneFeeBox.Text.Replace(" ", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var fee)) fee = 1500m;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IDeliveryService>().CreateZoneAsync(
                    new UpsertDeliveryZoneRequest(ZoneNameBox.Text.Trim(), ZoneDistrictsBox.Text.Trim(), fee, "09:00-12:00, 14:00-18:00", 4, true)));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Zone refusée", res.Error.Message, "error");
                return;
            }
            ZoneNameBox.Text = string.Empty;
            ZoneDistrictsBox.Text = string.Empty;
            DesktopUi.ShowToast("Zone créée", $"Zone {res.Value!.Name} ajoutée.", "success");
            await RefreshAsync();
        }, "AddDeliveryZone", AddZoneBtn);
    }
}
