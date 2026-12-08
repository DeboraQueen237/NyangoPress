using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Delivery;
using NyangoPress.Application.Orders;
using NyangoPress.Desktop.Services;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Customers;
using NyangoPress.Shared.Delivery;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Desktop.Views;

public partial class PosOrderView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record GarmentCardVm(
        Guid Id,
        string Code,
        string Name,
        string Category,
        string ImageUrl,
        BitmapImage? Thumbnail,
        string StartingPriceLabel);

    public sealed record CustomerOptionVm(Guid Id, string DisplayLabel, string? Address);

    public sealed class CartLineVm
    {
        public required string GarmentCode { get; init; }
        public required string GarmentName { get; init; }
        public required string ServiceCode { get; init; }
        public required string ServiceName { get; init; }
        public bool IsExpress { get; init; }
        public bool IsBulky { get; init; }
        public string? Color { get; init; }
        public string? Brand { get; init; }
        public string? DefectNotes { get; init; }
        public decimal FinalPriceFcfa { get; set; }
        public string OptionsLabel => $"{(IsExpress ? "EXP " : "")}{(IsBulky ? "VOL" : "")}".Trim();
        public string PriceLabel => DesktopUi.FormatFcfa(FinalPriceFcfa);
    }

    private readonly ObservableCollection<CartLineVm> _cart = [];
    private List<GarmentCardVm> _allGarments = [];
    private List<CatalogPriceDto> _prices = [];
    private decimal _lastTotalFcfa;
    private OrderDto? _lastCreatedOrder;

    public PosOrderView()
    {
        InitializeComponent();
        CartGrid.ItemsSource = _cart;
    }

    public async Task RefreshAsync()
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var catalog = sp.GetRequiredService<CatalogService>();
            var customers = sp.GetRequiredService<ICustomerService>();
            var delivery = sp.GetRequiredService<IDeliveryService>();

            var bundle = await catalog.GetBundleAsync(activeOnly: true);
            var custPage = await customers.SearchAsync(new CustomerQueryParams(Page: 1, PageSize: 200));
            var zones = await delivery.GetZonesAsync(activeOnly: true);
            return (bundle, custPage.Items, zones);
        });

        _prices = data.bundle.Prices.ToList();

        ServiceCombo.ItemsSource = data.bundle.Services;
        if (data.bundle.Services.Count > 0 && ServiceCombo.SelectedItem is null)
            ServiceCombo.SelectedIndex = 0;

        var custOptions = data.Items
            .Select(c => new CustomerOptionVm(c.Id, $"{c.FullName} ({c.Phone}) — {c.CustomerCode}", null))
            .ToList();
        var prevCustomer = (CustomerCombo.SelectedItem as CustomerOptionVm)?.Id;
        CustomerCombo.ItemsSource = custOptions;
        if (prevCustomer.HasValue)
            CustomerCombo.SelectedItem = custOptions.FirstOrDefault(c => c.Id == prevCustomer.Value);
        if (CustomerCombo.SelectedItem is null && custOptions.Count > 0)
            CustomerCombo.SelectedIndex = 0;

        ZoneCombo.ItemsSource = data.zones;
        if (data.zones.Count > 0 && ZoneCombo.SelectedItem is null)
            ZoneCombo.SelectedIndex = 0;

        _allGarments = data.bundle.Garments.Select(g =>
        {
            var minPrice = _prices.Where(p => p.GarmentTypeId == g.Id).Select(p => p.BasePrice).DefaultIfEmpty(1500m).Min();
            return new GarmentCardVm(
                g.Id,
                g.Code,
                g.Name,
                g.Category,
                g.ImageUrl,
                GarmentImageResolver.LoadGarmentImage(g.ImageUrl),
                $"Dès {DesktopUi.FormatFcfa(minPrice)}");
        }).ToList();

        ApplyGarmentFilter();
        await RecalculatePreviewAsync();
    }

    private void ApplyGarmentFilter()
    {
        var q = GarmentFilterBox.Text?.Trim() ?? string.Empty;
        GarmentGallery.ItemsSource = string.IsNullOrWhiteSpace(q)
            ? _allGarments
            : _allGarments.Where(g => g.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                                   || g.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
                                   || g.Code.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OnGarmentFilterChanged(object sender, TextChangedEventArgs e) => ApplyGarmentFilter();

    private async void OnGarmentCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: GarmentCardVm garment }) return;
        var service = ServiceCombo.SelectedItem as CatalogServiceDto;
        if (service is null)
        {
            DesktopUi.ShowToast("Prestation", "Veuillez choisir une prestation.", "warning");
            return;
        }

        var basePrice = _prices.FirstOrDefault(p => p.GarmentTypeId == garment.Id && p.ServiceTypeId == service.Id)?.BasePrice ?? 1500m;
        _cart.Add(new CartLineVm
        {
            GarmentCode = garment.Code,
            GarmentName = garment.Name,
            ServiceCode = service.Code,
            ServiceName = service.Name,
            IsExpress = ItemExpressCheck.IsChecked == true,
            IsBulky = ItemBulkyCheck.IsChecked == true,
            Color = string.IsNullOrWhiteSpace(ItemColorBox.Text) ? null : ItemColorBox.Text.Trim(),
            Brand = string.IsNullOrWhiteSpace(ItemBrandBox.Text) ? null : ItemBrandBox.Text.Trim(),
            DefectNotes = string.IsNullOrWhiteSpace(ItemDefectsBox.Text) ? null : ItemDefectsBox.Text.Trim(),
            FinalPriceFcfa = basePrice
        });

        ItemBrandBox.Text = string.Empty;
        ItemDefectsBox.Text = string.Empty;
        CartHeaderText.Text = $"Articles dans le panier ({_cart.Count})";
        await RecalculatePreviewAsync();
    }

    private async void OnRemoveCartItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: CartLineVm line })
        {
            _cart.Remove(line);
            CartHeaderText.Text = $"Articles dans le panier ({_cart.Count})";
            await RecalculatePreviewAsync();
        }
    }

    private async void OnClearCartClick(object sender, RoutedEventArgs e)
    {
        _cart.Clear();
        CartHeaderText.Text = "Articles dans le panier (0)";
        await RecalculatePreviewAsync();
    }

    private async void OnDeliveryOptionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var opt = SelectedDeliveryOption();
        var needsDelivery = opt != DeliveryOption.StorePickup;
        ZoneCombo.IsEnabled = needsDelivery;
        DeliveryAddressPanel.Visibility = needsDelivery ? Visibility.Visible : Visibility.Collapsed;
        await RecalculatePreviewAsync();
    }

    private async void OnPricingInputChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) await RecalculatePreviewAsync();
    }

    private async void OnPricingCheckChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) await RecalculatePreviewAsync();
    }

    private async void OnPricingTextLostFocus(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) await RecalculatePreviewAsync();
    }

    private void OnDepositChanged(object sender, TextChangedEventArgs e) => UpdateRemainingLabel();

    private DeliveryOption SelectedDeliveryOption()
    {
        if (DeliveryOptionCombo.SelectedItem is ComboBoxItem { Tag: string tag }
            && Enum.TryParse<DeliveryOption>(tag, out var parsed))
            return parsed;
        return DeliveryOption.StorePickup;
    }

    private async Task RecalculatePreviewAsync()
    {
        var cust = CustomerCombo.SelectedItem as CustomerOptionVm;
        if (cust is null || _cart.Count == 0)
        {
            _lastTotalFcfa = 0m;
            SubtotalText.Text = "0 FCFA";
            DeliveryFeeText.Text = "0 FCFA";
            DiscountText.Text = "-0 FCFA";
            TotalText.Text = "0 FCFA";
            UpdateRemainingLabel();
            return;
        }

        var deliveryOpt = SelectedDeliveryOption();
        var zoneId = deliveryOpt != DeliveryOption.StorePickup ? (ZoneCombo.SelectedItem as DeliveryZoneDto)?.Id : null;

        var req = new OrderPricePreviewRequest(
            cust.Id,
            deliveryOpt,
            zoneId,
            OrderExpressCheck.IsChecked == true,
            string.IsNullOrWhiteSpace(PromoCodeBox.Text) ? null : PromoCodeBox.Text.Trim(),
            _cart.Select(c => new CreateOrderItemRequest(
                c.GarmentCode, c.ServiceCode, c.IsExpress, c.IsBulky, c.Color, c.Brand, null, c.DefectNotes, null)).ToList());

        var res = await DesktopUi.Host.RunInScopeAsync(sp =>
            sp.GetRequiredService<IOrderService>().PreviewPriceAsync(req));

        if (!res.IsSuccess || res.Value is null) return;

        var preview = res.Value;
        for (var i = 0; i < Math.Min(_cart.Count, preview.Lines.Count); i++)
            _cart[i].FinalPriceFcfa = preview.Lines[i].FinalPriceFcfa;

        CartGrid.Items.Refresh();
        _lastTotalFcfa = preview.TotalFcfa;
        SubtotalText.Text = DesktopUi.FormatFcfa(preview.SubtotalFcfa);
        DeliveryFeeText.Text = DesktopUi.FormatFcfa(preview.DeliveryFeeFcfa);
        DiscountText.Text = $"-{DesktopUi.FormatFcfa(preview.DiscountFcfa)}";
        TotalText.Text = DesktopUi.FormatFcfa(preview.TotalFcfa);
        UpdateRemainingLabel();
    }

    private void UpdateRemainingLabel()
    {
        if (RemainingText is null) return;
        var deposit = ParseFcfa(DepositBox.Text);
        var remaining = Math.Max(0m, _lastTotalFcfa - deposit);
        RemainingText.Text = DesktopUi.FormatFcfa(remaining);
    }

    private static decimal ParseFcfa(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0m;
        var cleaned = raw.Replace(" ", string.Empty).Replace(",", ".");
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0m ? v : 0m;
    }

    private async void OnCreateOrderClick(object sender, RoutedEventArgs e)
    {
        var cust = CustomerCombo.SelectedItem as CustomerOptionVm;
        if (cust is null)
        {
            DesktopUi.ShowToast("Client requis", "Sélectionnez un client avant de valider le dépôt.", "warning");
            return;
        }
        if (_cart.Count == 0)
        {
            DesktopUi.ShowToast("Panier vide", "Cliquez sur au moins un vêtement dans la galerie.", "warning");
            return;
        }
        if (AcceptTermsCheck.IsChecked != true)
        {
            DesktopUi.ShowToast("CGV", "Veuillez confirmer l'acceptation des conditions de dépôt.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var deliveryOpt = SelectedDeliveryOption();
            var zoneId = deliveryOpt != DeliveryOption.StorePickup ? (ZoneCombo.SelectedItem as DeliveryZoneDto)?.Id : null;
            var deposit = ParseFcfa(DepositBox.Text);

            var req = new CreateOrderRequest(
                cust.Id,
                deliveryOpt,
                zoneId,
                deliveryOpt != DeliveryOption.StorePickup ? DeliveryAddressBox.Text.Trim() : null,
                OrderExpressCheck.IsChecked == true,
                null,
                deposit,
                string.IsNullOrWhiteSpace(PromoCodeBox.Text) ? null : PromoCodeBox.Text.Trim(),
                true,
                null,
                _cart.Select(c => new CreateOrderItemRequest(
                    c.GarmentCode, c.ServiceCode, c.IsExpress, c.IsBulky, c.Color, c.Brand, null, c.DefectNotes, null)).ToList());

            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IOrderService>().CreateAsync(req));

            if (!res.IsSuccess || res.Value is null)
            {
                DesktopUi.ShowToast("Validation refusée", res.Error.Message, "error");
                return;
            }

            _lastCreatedOrder = res.Value;
            CreatedOrderHeader.Text = $"✓ Dépôt validé — Ticket {_lastCreatedOrder.TicketNumber}";
            CreatedOrderCodes.Text =
                $"Facture : {_lastCreatedOrder.InvoiceNumber}  ·  Reçu : {_lastCreatedOrder.ReceiptNumber}\n" +
                $"Libellé : {_lastCreatedOrder.DocumentLabel}\n" +
                $"QR unique : {_lastCreatedOrder.DocumentQrCode}";
            CreatedOrderPanel.Visibility = Visibility.Visible;

            _cart.Clear();
            CartHeaderText.Text = "Articles dans le panier (0)";
            DepositBox.Text = "0";
            PromoCodeBox.Text = string.Empty;
            await RecalculatePreviewAsync();

            DesktopUi.ShowToast("Commande créée", $"Ticket {_lastCreatedOrder.TicketNumber} enregistré dans MySQL 8.0.", "success");
        }, "CreateOrder", ValidateOrderBtn);
    }

    private async void OnOpenInvoicePdfClick(object sender, RoutedEventArgs e)
    {
        if (_lastCreatedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GenerateInvoicePdfAsync(_lastCreatedOrder.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "PosInvoicePdf");
    }

    private async void OnOpenTicketPdfClick(object sender, RoutedEventArgs e)
    {
        if (_lastCreatedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GenerateThermalTicketPdfAsync(_lastCreatedOrder.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "PosTicketPdf");
    }

    private async void OnOpenTagsPdfClick(object sender, RoutedEventArgs e)
    {
        if (_lastCreatedOrder is null) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GenerateGarmentTagsPdfAsync(_lastCreatedOrder.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "PosTagsPdf");
    }

    private void OnGoAddCustomerClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("customers");
}
