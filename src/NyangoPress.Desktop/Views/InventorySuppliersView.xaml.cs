using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Equipment;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Knowledge;
using NyangoPress.Application.Suppliers;
using NyangoPress.Desktop.Services;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Documents;

namespace NyangoPress.Desktop.Views;

public partial class InventorySuppliersView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record StockRowVm(
        Guid Id,
        string Sku,
        string Name,
        string QtyLabel,
        string ThresholdLabel,
        string CostLabel,
        string AlertLabel);

    public sealed record StainCardVm(string Header, string ProductsLabel, string StepsText, string WarningLabel);

    private IReadOnlyList<ProductStockDto> _products = [];

    public InventorySuppliersView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var stockSvc = sp.GetRequiredService<IStockService>();
            var supSvc = sp.GetRequiredService<ISupplierService>();
            var poSvc = sp.GetRequiredService<IPurchaseOrderService>();
            var eqSvc = sp.GetRequiredService<IEquipmentService>();
            var stainSvc = sp.GetRequiredService<IStainGuideService>();

            var products = await stockSvc.GetProductsAsync();
            var stockVal = await stockSvc.GetStockValueAsync();
            var suppliers = await supSvc.GetAsync();
            var pos = await poSvc.GetAsync();
            var equipment = await eqSvc.GetAsync();
            var stains = await stainSvc.SearchAsync(StainQueryBox.Text?.Trim(), null);

            return (products, stockVal, suppliers, pos, equipment, stains);
        });

        _products = data.products;
        StockValueText.Text = $"Valeur totale stock : {DesktopUi.FormatFcfa(data.stockVal)}";

        StocksGrid.ItemsSource = data.products.Select(p => new StockRowVm(
            p.Id,
            p.Sku,
            p.Name,
            $"{p.QuantityOnHand:N2} {p.Unit}",
            $"{p.MinThreshold:N2} {p.Unit}",
            DesktopUi.FormatFcfa(p.UnitCost),
            p.IsOutOfStock ? "⛔ RUPTURE" : p.IsBelowThreshold ? "⚠ SOUS SEUIL" : "✓ Normal")).ToList();

        StockProductCombo.ItemsSource = data.products;
        PoProductCombo.ItemsSource = data.products;
        if (data.products.Count > 0)
        {
            if (StockProductCombo.SelectedItem is null) StockProductCombo.SelectedIndex = 0;
            if (PoProductCombo.SelectedItem is null) PoProductCombo.SelectedIndex = 0;
        }

        SuppliersGrid.ItemsSource = data.suppliers;
        PoSupplierCombo.ItemsSource = data.suppliers;
        if (data.suppliers.Count > 0 && PoSupplierCombo.SelectedItem is null) PoSupplierCombo.SelectedIndex = 0;

        PurchaseOrdersGrid.ItemsSource = data.pos;
        EquipmentGrid.ItemsSource = data.equipment;

        StainList.ItemsSource = data.stains.Select(s => new StainCardVm(
            $"{s.Stain} — Textile : {s.Fabric}",
            string.IsNullOrWhiteSpace(s.Products) ? "Produits standards pressing" : $"Produits : {s.Products}",
            string.Join("\n", s.Steps.Select((step, idx) => $"{idx + 1}. {step}")),
            string.IsNullOrWhiteSpace(s.Warning) ? string.Empty : $"⚠ Précaution : {s.Warning}")).ToList();
    }

    private async void OnStockInClick(object sender, RoutedEventArgs e)
        => await RecordStockMovementAsync(StockMovementType.Entry, positive: true, StockInBtn);

    private async void OnStockOutClick(object sender, RoutedEventArgs e)
        => await RecordStockMovementAsync(StockMovementType.Consumption, positive: false, StockOutBtn);

    private async Task RecordStockMovementAsync(StockMovementType type, bool positive, System.Windows.Controls.Button btn)
    {
        if (StockProductCombo.SelectedItem is not ProductStockDto product) return;
        if (!decimal.TryParse(StockQtyBox.Text.Replace(",", "."), NumberStyles.Number, CultureInfo.InvariantCulture, out var qty) || qty <= 0m)
        {
            DesktopUi.ShowToast("Quantité invalide", "Saisissez une quantité positive.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var signedQty = positive ? qty : -qty;
            var mv = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IStockService>().RecordMovementAsync(
                    new RecordStockMovementCommand(product.Id, type, signedQty, StockReasonBox.Text.Trim())));

            DesktopUi.ShowToast("Stock mis à jour", $"{mv.ProductName} : nouveau stock = {mv.QuantityAfter:N2} {product.Unit}.", "success");
            await RefreshAsync();
        }, "RecordStockMovement", btn);
    }

    private async void OnAddSupplierClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SupNameBox.Text)) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var sup = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<ISupplierService>().CreateAsync(
                    new SaveSupplierCommand(SupNameBox.Text.Trim(), null, null, SupPhoneBox.Text.Trim(), SupPhoneBox.Text.Trim(), "Douala", 3)));
            SupNameBox.Text = string.Empty;
            SupPhoneBox.Text = string.Empty;
            DesktopUi.ShowToast("Fournisseur ajouté", sup.Name, "success");
            await RefreshAsync();
        }, "AddSupplier", AddSupBtn);
    }

    private async void OnCreatePoClick(object sender, RoutedEventArgs e)
    {
        var sup = PoSupplierCombo.SelectedItem as SupplierDto;
        var prod = PoProductCombo.SelectedItem as ProductStockDto;
        if (sup is null || prod is null) return;
        if (!decimal.TryParse(PoQtyBox.Text.Replace(",", "."), NumberStyles.Number, CultureInfo.InvariantCulture, out var qty) || qty <= 0m) qty = 10m;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var po = await DesktopUi.Host.RunInScopeAsync(async sp =>
            {
                var svc = sp.GetRequiredService<IPurchaseOrderService>();
                var draft = await svc.CreateDraftAsync(new CreatePurchaseOrderCommand(
                    sup.Id,
                    DateOnly.FromDateTime(DateTime.Today.AddDays(3)),
                    "Créé depuis NyangoPress Desktop",
                    [new PurchaseOrderLineInput(prod.Id, qty, prod.UnitCost > 0m ? prod.UnitCost : 2500m)]));
                await svc.SendToSupplierAsync(draft.Id);
                return draft;
            });

            DesktopUi.ShowToast("Bon de commande créé", $"BC {po.Number} prêt ({DesktopUi.FormatFcfa(po.Total)}).", "success");
            await RefreshAsync();
        }, "CreatePurchaseOrder", CreatePoBtn);
    }

    private async void OnPoPdfClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: PurchaseOrderDto po } btn) return;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var doc = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DocumentService>().GeneratePurchaseOrderPdfAsync(po.Id));
            if (doc is not null) DesktopDocumentHelper.SaveAndOpenPdf(doc.Value.FileName, doc.Value.Pdf);
        }, "PoPdf", btn);
    }

    private async void OnReceivePoClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: PurchaseOrderDto po } btn) return;
        if (po.Status == PurchaseOrderStatus.Received)
        {
            DesktopUi.ShowToast("Déjà réceptionné", $"Le BC {po.Number} a déjà été entré en stock.", "info");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var lines = po.Lines
                .Select(l => new ReceivedLineInput(l.ProductId, Math.Max(0m, l.QuantityOrdered - l.QuantityReceived)))
                .Where(l => l.QuantityReceived > 0m)
                .ToList();

            if (lines.Count == 0) return;

            await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<IPurchaseOrderService>().ReceiveAsync(new ReceivePurchaseOrderCommand(po.Id, lines)));

            DesktopUi.ShowToast("Réception enregistrée", $"Les quantités du BC {po.Number} ont été ajoutées au stock.", "success");
            await RefreshAsync();
        }, "ReceivePo", btn);
    }

    private async void OnSearchStainClick(object sender, RoutedEventArgs e)
        => await DesktopUi.RunSafeAsync(RefreshAsync, "SearchStainGuide");
}
