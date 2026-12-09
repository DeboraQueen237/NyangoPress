using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Orders;
using NyangoPress.Desktop.Services;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Desktop.Views;

public partial class StorageView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record UnassignedItemVm(
        Guid ItemId,
        string GarmentName,
        string Subtitle,
        string QrCode,
        BitmapImage? Thumbnail);

    public sealed record RackSlotVm(
        Guid LocationId,
        string Code,
        bool IsOccupied,
        string StateLabel,
        string OccupantText,
        string ActionLabel,
        System.Windows.Media.Brush CardBg,
        System.Windows.Media.Brush CardBorder,
        System.Windows.Media.Brush StateColor);

    private UnassignedItemVm? _pendingAssignItem;
    private IReadOnlyList<StorageLocationDto> _lastLocations = [];

    public StorageView()
    {
        InitializeComponent();
        Loaded += (_, _) => ThemeManager.ThemeChanged += OnThemeChanged;
        Unloaded += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(bool _) => Dispatcher.Invoke(BindRackCards);

    public async Task RefreshAsync()
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var svc = sp.GetRequiredService<IOrderService>();
            var locations = await svc.GetStorageLocationsAsync();
            var unassigned = await svc.GetUnassignedStorageItemsAsync();
            return (locations, unassigned);
        });

        var total = data.locations.Count;
        var occupied = data.locations.Count(l => l.IsOccupied);
        KpiTotalRacks.Text = total.ToString();
        KpiFreeRacks.Text = (total - occupied).ToString();
        KpiOccupiedRacks.Text = occupied.ToString();
        KpiWaitingItems.Text = data.unassigned.Count.ToString();

        UnassignedList.ItemsSource = data.unassigned.Select(u => new UnassignedItemVm(
            u.ItemId,
            u.GarmentName,
            $"{u.TicketNumber} · {u.CustomerName} ({DesktopUi.ItemStatusLabel(u.Status)})",
            u.QrCode,
            GarmentImageResolver.LoadGarmentImage(u.GarmentImageUrl))).ToList();

        _lastLocations = data.locations;
        BindRackCards();
    }

    private void BindRackCards()
    {
        var dark = ThemeManager.IsDark;
        var freeBg = new SolidColorBrush(dark ? System.Windows.Media.Color.FromRgb(18, 54, 34) : System.Windows.Media.Color.FromRgb(236, 253, 245));
        var freeBorder = new SolidColorBrush(dark ? System.Windows.Media.Color.FromRgb(74, 222, 128) : System.Windows.Media.Color.FromRgb(21, 128, 61));
        var occBg = new SolidColorBrush(dark ? System.Windows.Media.Color.FromRgb(59, 43, 13) : System.Windows.Media.Color.FromRgb(254, 243, 199));
        var occBorder = new SolidColorBrush(dark ? System.Windows.Media.Color.FromRgb(251, 191, 36) : System.Windows.Media.Color.FromRgb(180, 83, 9));

        RackCardsList.ItemsSource = _lastLocations.Select(l => new RackSlotVm(
            l.Id,
            l.Code,
            l.IsOccupied,
            l.IsOccupied ? "OCCUPÉ" : "LIBRE",
            l.IsOccupied
                ? $"{l.CurrentTicketNumber}\n{l.CurrentItemLabel ?? "Vêtement"}"
                : "Emplacement disponible",
            l.IsOccupied ? "Libérer cintre" : "Affecter ici",
            l.IsOccupied ? occBg : freeBg,
            l.IsOccupied ? occBorder : freeBorder,
            l.IsOccupied ? occBorder : freeBorder)).ToList();
    }

    private void OnSelectItemToAssignClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: UnassignedItemVm vm })
        {
            _pendingAssignItem = vm;
            SelectedForAssignHint.Text = $"▶ Sélectionné : {vm.GarmentName} ({vm.QrCode}) — Cliquez maintenant sur un cintre LIBRE (vert) à droite !";
        }
    }

    private async void OnAutoAssignClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: UnassignedItemVm vm } btn) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().AutoAssignStorageAsync(vm.ItemId));

            if (!res.IsSuccess || res.Value is null)
            {
                DesktopUi.ShowToast("Rangement impossible", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Vêtement rangé !", $"{vm.GarmentName} placé sur le cintre {res.Value.StorageLocationCode}.", "success");
            _pendingAssignItem = null;
            SelectedForAssignHint.Text = "Cliquez sur « Ranger auto » ou sélectionnez un habit puis cliquez sur un cintre vert.";
            await RefreshAsync();
        }, "AutoAssignStorage", btn);
    }

    private async void OnRackActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: RackSlotVm slot } btn) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            if (slot.IsOccupied)
            {
                var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                    sp.GetRequiredService<IOrderService>().ReleaseStorageLocationAsync(slot.LocationId));
                if (!res.IsSuccess)
                {
                    DesktopUi.ShowToast("Libération impossible", res.Error.Message, "error");
                    return;
                }
                DesktopUi.ShowToast("Cintre libéré", $"L'emplacement {slot.Code} est de nouveau disponible.", "info");
                await RefreshAsync();
                return;
            }

            if (_pendingAssignItem is null)
            {
                DesktopUi.ShowToast("Choisissez un vêtement", "Cliquez d'abord sur « Choisir » sur un vêtement à gauche.", "warning");
                return;
            }

            var assign = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().AssignStorageAsync(
                    _pendingAssignItem.ItemId,
                    new AssignStorageRequest(slot.LocationId)));

            if (!assign.IsSuccess)
            {
                DesktopUi.ShowToast("Affectation refusée", assign.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Rangé avec succès", $"{_pendingAssignItem.GarmentName} → Cintre {slot.Code}.", "success");
            _pendingAssignItem = null;
            SelectedForAssignHint.Text = "Cliquez sur « Ranger auto » ou sélectionnez un habit puis cliquez sur un cintre vert.";
            await RefreshAsync();
        }, "RackSlotAction", btn);
    }

    private async void OnBulkCreateClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(BulkStartBox.Text.Trim(), out var start) || !int.TryParse(BulkCountBox.Text.Trim(), out var count) || count <= 0)
        {
            DesktopUi.ShowToast("Paramètres invalides", "Vérifiez le numéro de départ et le nombre de cintres.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().BulkCreateStorageLocationsAsync(
                    new BulkCreateStorageLocationsRequest(BulkAisleBox.Text.Trim(), BulkRackBox.Text.Trim(), start, count)));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Création impossible", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Portants ajoutés", $"{res.Value!.Count} nouvel(s) emplacement(s) généré(s).", "success");
            await RefreshAsync();
        }, "BulkCreateRacks", BulkCreateBtn);
    }
}
