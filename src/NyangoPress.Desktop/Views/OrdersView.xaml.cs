using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Orders;
using NyangoPress.Desktop.Services;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Desktop.Views;

public partial class OrdersView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record OrderRowVm(
        Guid Id,
        string TicketNumber,
        string CustomerName,
        string StatusLabel,
        string PiecesLabel,
        string TotalLabel,
        string BalanceLabel);

    public sealed record DetailItemVm(
        string GarmentName,
        string ServiceName,
        string StatusLabel,
        string RackLabel);

    private OrderDto? _selectedOrder;

    public OrdersView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var search = SearchBox.Text?.Trim();
        OrderStatus? status = null;
        if (StatusFilterCombo.SelectedItem is ComboBoxItem { Tag: string tag }
            && !string.IsNullOrWhiteSpace(tag)
            && Enum.TryParse<OrderStatus>(tag, out var parsed))
            status = parsed;

        var page = await DesktopUi.Host.RunInScopeAsync(sp =>
            sp.GetRequiredService<IOrderService>().SearchAsync(new OrderQueryParams(search, status, Page: 1, PageSize: 100)));

        OrdersGrid.ItemsSource = page.Items.Select(o => new OrderRowVm(
            o.Id,
            o.TicketNumber,
            o.CustomerName,
            DesktopUi.OrderStatusLabel(o.Status),
            $"{o.ReadyItemsCount}/{o.ItemsCount}",
            DesktopUi.FormatFcfa(o.TotalFcfa),
            DesktopUi.FormatFcfa(o.BalanceFcfa))).ToList();

        if (_selectedOrder is not null)
        {
            await LoadOrderDetailAsync(_selectedOrder.Id);
        }
    }

    private async Task LoadOrderDetailAsync(Guid orderId)
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var res = await sp.GetRequiredService<IOrderService>().GetByIdAsync(orderId);
            if (!res.IsSuccess || res.Value is null) return ((OrderDto?)null, (byte[]?)null);
            var qrPayload = string.IsNullOrWhiteSpace(res.Value.DocumentQrCode)
                ? $"NYP-DOC|{res.Value.TicketNumber}"
                : res.Value.DocumentQrCode;
            var qrPng = sp.GetRequiredService<IQrCodeService>().GeneratePng(qrPayload, 6);
            return (res.Value, qrPng);
        });

        _selectedOrder = data.Item1;
        if (_selectedOrder is null)
        {
            EmptySelectionHint.Visibility = Visibility.Visible;
            DetailPanel.Visibility = Visibility.Collapsed;
            return;
        }

        EmptySelectionHint.Visibility = Visibility.Collapsed;
        DetailPanel.Visibility = Visibility.Visible;

        DetailTicketText.Text = $"{_selectedOrder.TicketNumber} · {DesktopUi.OrderStatusLabel(_selectedOrder.Status)}";
        DetailCustomerText.Text = $"{_selectedOrder.CustomerName} ({_selectedOrder.CustomerPhone})";
        DetailCodesText.Text =
            $"Facture : {_selectedOrder.InvoiceNumber} · Reçu : {_selectedOrder.ReceiptNumber}\n" +
            $"Code retrait : {_selectedOrder.TrackingCode} · QR : {_selectedOrder.DocumentQrCode}";
        DetailLabelText.Text = _selectedOrder.DocumentLabel;
        DetailQrImage.Source = data.Item2 is not null ? GarmentImageResolver.FromPngBytes(data.Item2) : null;

        if (_selectedOrder.IsTrackingExpired)
        {
            TrackingBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 226, 226));
            TrackingBadgeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
            TrackingBadgeText.Text = "Lien de suivi expiré (commande clôturée)";
        }
        else
        {
            TrackingBadge.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(230, 247, 245));
            TrackingBadgeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 148, 136));
            TrackingBadgeText.Text = $"Lien de suivi actif · Réf: {_selectedOrder.TrackingToken}";
        }

        DetailItemsGrid.ItemsSource = _selectedOrder.Items.Select(i => new DetailItemVm(
            i.GarmentName,
            i.ServiceName,
            DesktopUi.ItemStatusLabel(i.Status),
            i.StorageLocationCode ?? "À ranger")).ToList();

        DetailTotalText.Text = DesktopUi.FormatFcfa(_selectedOrder.TotalFcfa + _selectedOrder.StorageFeeFcfa);
        DetailPaidText.Text = DesktopUi.FormatFcfa(_selectedOrder.PaidFcfa);
        DetailBalanceText.Text = DesktopUi.FormatFcfa(_selectedOrder.BalanceFcfa);
        PickupPaymentBox.Text = _selectedOrder.BalanceFcfa.ToString("0", CultureInfo.InvariantCulture);

        var canPickup = _selectedOrder.Status is OrderStatus.Ready or OrderStatus.PartiallyReady;
        PickupActionPanel.Visibility = canPickup ? Visibility.Visible : Visibility.Collapsed;
        CancelOrderBtn.Visibility = _selectedOrder.Status is OrderStatus.Received or OrderStatus.InProgress ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnOrderSelected(object sender, SelectionChangedEventArgs e)
    {
        if (OrdersGrid.SelectedItem is OrderRowVm row)
            await DesktopUi.RunSafeAsync(() => LoadOrderDetailAsync(row.Id), "SelectOrder");
    }

    private async void OnSearchClick(object sender, RoutedEventArgs e)
        => await DesktopUi.RunSafeAsync(RefreshAsync, "SearchOrders");

    private async void OnSearchKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            await DesktopUi.RunSafeAsync(RefreshAsync, "SearchOrdersEnter");
    }

    private async void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            await DesktopUi.RunSafeAsync(RefreshAsync, "FilterOrders");
    }

    private async void OnInvoicePdfClick(object sender, RoutedEventArgs e)
    {
        if (_selectedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GenerateInvoicePdfAsync(_selectedOrder.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "OrderInvoicePdf", BtnInvoicePdf);
    }

    private async void OnTicketPdfClick(object sender, RoutedEventArgs e)
    {
        if (_selectedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GenerateThermalTicketPdfAsync(_selectedOrder.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "OrderTicketPdf", BtnTicketPdf);
    }

    private async void OnTagsPdfClick(object sender, RoutedEventArgs e)
    {
        if (_selectedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GenerateGarmentTagsPdfAsync(_selectedOrder.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "OrderTagsPdf", BtnTagsPdf);
    }

    private async void OnPickupClick(object sender, RoutedEventArgs e)
    {
        if (_selectedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var payment = decimal.TryParse(PickupPaymentBox.Text.Replace(" ", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0m;
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().PickupAsync(
                    _selectedOrder.Id,
                    new PickupOrderRequest(payment, null, false, null, _selectedOrder.RowVersion)));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Retrait refusé", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Retrait validé", $"Commande {_selectedOrder.TicketNumber} remise au client. Lien de suivi expiré.", "success");
            await RefreshAsync();
        }, "PickupOrder", PickupBtn);
    }

    private async void OnCancelOrderClick(object sender, RoutedEventArgs e)
    {
        if (_selectedOrder is null) return;
        var confirm = System.Windows.MessageBox.Show(
            $"Confirmer l'annulation de la commande {_selectedOrder.TicketNumber} ?",
            "Annulation commande",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().CancelAsync(
                    _selectedOrder.Id,
                    new CancelOrderRequest("Annulée au comptoir Desktop", _selectedOrder.RowVersion)));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Annulation impossible", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Commande annulée", $"Ticket {_selectedOrder.TicketNumber} annulé.", "warning");
            await RefreshAsync();
        }, "CancelOrder", CancelOrderBtn);
    }
}
