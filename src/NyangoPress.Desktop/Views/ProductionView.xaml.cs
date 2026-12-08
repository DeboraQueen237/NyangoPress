using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Orders;
using NyangoPress.Desktop.Services;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Desktop.Views;

public partial class ProductionView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record ProductionRowVm(
        Guid ItemId,
        string TicketNumber,
        string QrCode,
        string GarmentName,
        string ServiceName,
        string CustomerName,
        ItemStatus Status,
        string StatusLabel,
        string RackLabel,
        long RowVersion,
        ItemStatus? NextStatus,
        string NextActionLabel);

    public ProductionView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        ItemStatus? filter = null;
        if (StageFilterCombo.SelectedItem is ComboBoxItem { Tag: string tag }
            && !string.IsNullOrWhiteSpace(tag)
            && Enum.TryParse<ItemStatus>(tag, out var parsed))
            filter = parsed;

        var items = await DesktopUi.Host.RunInScopeAsync(sp =>
            sp.GetRequiredService<IOrderService>().GetProductionQueueAsync(filter));

        ProductionGrid.ItemsSource = items.Select(i =>
        {
            var next = NextStatusFor(i.Status);
            var action = next.HasValue ? $"→ {DesktopUi.ItemStatusLabel(next.Value)}" : "✓ Terminé";
            return new ProductionRowVm(
                i.ItemId,
                i.TicketNumber,
                i.QrCode,
                i.GarmentName,
                i.ServiceName,
                i.CustomerName,
                i.Status,
                DesktopUi.ItemStatusLabel(i.Status),
                i.StorageLocationCode ?? "-",
                i.RowVersion,
                next,
                action);
        }).ToList();
    }

    private static ItemStatus? NextStatusFor(ItemStatus current) => current switch
    {
        ItemStatus.Received => ItemStatus.Sorted,
        ItemStatus.Sorted => ItemStatus.InTreatment,
        ItemStatus.InTreatment => ItemStatus.QualityCheck,
        ItemStatus.QualityCheck => ItemStatus.Ready,
        _ => null
    };

    private async void OnAdvanceRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: ProductionRowVm row } btn || !row.NextStatus.HasValue)
            return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var subStep = row.NextStatus.Value == ItemStatus.InTreatment ? TreatmentSubStep.Washing : TreatmentSubStep.None;
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().AdvanceItemStatusAsync(
                    row.ItemId,
                    new AdvanceItemStatusRequest(row.NextStatus.Value, subStep, "Avancé depuis Atelier Desktop", null, row.RowVersion)));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Transition refusée", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Atelier mis à jour", $"{row.GarmentName} → {DesktopUi.ItemStatusLabel(row.NextStatus.Value)}", "success");
            await RefreshAsync();
        }, "AdvanceProductionItem", btn);
    }

    private async void OnScanQrClick(object sender, RoutedEventArgs e) => await ExecuteQrScanAsync();

    private async void OnQrKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await ExecuteQrScanAsync();
    }

    private async Task ExecuteQrScanAsync()
    {
        var code = QrScanBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(code)) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().ScanQrAsync(new QrScanRequest(code)));

            if (!res.IsSuccess || res.Value is null)
            {
                DesktopUi.ShowToast("Scan QR", res.Error.Message, "error");
                return;
            }

            QrScanBox.Text = string.Empty;
            DesktopUi.ShowToast(
                "Pièce scannée",
                $"Ticket {res.Value.TicketNumber} : {DesktopUi.ItemStatusLabel(res.Value.PreviousStatus)} → {DesktopUi.ItemStatusLabel(res.Value.CurrentStatus)}",
                "success");
            await RefreshAsync();
        }, "ScanQr", ScanAdvanceBtn);
    }

    private async void OnStageFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            await DesktopUi.RunSafeAsync(RefreshAsync, "FilterProduction");
    }
}
