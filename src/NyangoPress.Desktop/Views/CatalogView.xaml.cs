using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using NyangoPress.Desktop.Services;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Shared.Catalog;

namespace NyangoPress.Desktop.Views;

public partial class CatalogView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record GarmentCardVm(
        Guid Id,
        string Code,
        string Name,
        string NameEn,
        string Category,
        string Icon,
        bool IsActive,
        string ImageUrl,
        BitmapImage? Thumbnail);

    private Guid? _editingGarmentId;
    private string _selectedImagePayload = "Assets/Garments/shirt.png";

    public CatalogView()
    {
        InitializeComponent();
        StylePresetCombo.ItemsSource = GarmentImageResolver.StylePresets;
        StylePresetCombo.SelectedIndex = 0;
        GarmentPreviewImg.Source = GarmentImageResolver.LoadGarmentImage(_selectedImagePayload);
    }

    public async Task RefreshAsync()
    {
        var bundle = await DesktopUi.Host.RunInScopeAsync(sp =>
            sp.GetRequiredService<CatalogService>().GetBundleAsync(activeOnly: false));

        GarmentsGallery.ItemsSource = bundle.Garments.Select(g => new GarmentCardVm(
            g.Id, g.Code, g.Name, g.NameEn, g.Category, g.Icon, g.IsActive, g.ImageUrl,
            GarmentImageResolver.LoadGarmentImage(g.ImageUrl))).ToList();

        PriceGarmentCombo.ItemsSource = bundle.Garments;
        PriceServiceCombo.ItemsSource = bundle.Services;
        if (bundle.Garments.Count > 0 && PriceGarmentCombo.SelectedItem is null) PriceGarmentCombo.SelectedIndex = 0;
        if (bundle.Services.Count > 0 && PriceServiceCombo.SelectedItem is null) PriceServiceCombo.SelectedIndex = 0;

        PricesGrid.ItemsSource = bundle.Prices;
        PromosGrid.ItemsSource = bundle.Promotions;
    }

    private void OnNewGarmentClick(object sender, RoutedEventArgs e)
    {
        _editingGarmentId = null;
        GarmentFormTitle.Text = "Ajouter un nouveau vêtement";
        GarmentCodeBox.Text = string.Empty;
        GarmentNameBox.Text = string.Empty;
        GarmentNameEnBox.Text = string.Empty;
        GarmentBasePriceBox.Text = "2000";
        GarmentActiveCheck.IsChecked = true;
        StylePresetCombo.SelectedIndex = 0;
        _selectedImagePayload = "Assets/Garments/shirt.png";
        GarmentPreviewImg.Source = GarmentImageResolver.LoadGarmentImage(_selectedImagePayload);
    }

    private void OnSelectGarmentClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: GarmentCardVm g }) return;

        _editingGarmentId = g.Id;
        GarmentFormTitle.Text = $"Modifier — {g.Name} ({g.Code})";
        GarmentCodeBox.Text = g.Code;
        GarmentNameBox.Text = g.Name;
        GarmentNameEnBox.Text = g.NameEn;
        GarmentCategoryCombo.Text = g.Category;
        GarmentActiveCheck.IsChecked = g.IsActive;
        _selectedImagePayload = g.ImageUrl;
        GarmentPreviewImg.Source = g.Thumbnail ?? GarmentImageResolver.LoadGarmentImage(g.ImageUrl);
    }

    private void OnStylePresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StylePresetCombo.SelectedItem is GarmentImageResolver.GarmentStylePreset preset)
        {
            _selectedImagePayload = preset.ResourcePath;
            GarmentPreviewImg.Source = GarmentImageResolver.LoadGarmentImage(_selectedImagePayload);
        }
    }

    private void OnImportPhotoClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Sélectionner la photo du vêtement",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var bytes = File.ReadAllBytes(dlg.FileName);
            var ext = Path.GetExtension(dlg.FileName).TrimStart('.').ToLowerInvariant();
            var mime = ext == "jpg" ? "image/jpeg" : $"image/{ext}";
            _selectedImagePayload = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            GarmentPreviewImg.Source = GarmentImageResolver.FromPngBytes(bytes);
            DesktopUi.ShowToast("Photo chargée", "L'image personnalisée sera enregistrée avec le vêtement.", "info");
        }
        catch (IOException ex)
        {
            DesktopDiagnostics.LogError("ImportGarmentPhoto", ex);
            DesktopUi.ShowToast("Lecture image impossible", ex.Message, "error");
        }
    }

    private async void OnSaveGarmentClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(GarmentCodeBox.Text) || string.IsNullOrWhiteSpace(GarmentNameBox.Text))
        {
            DesktopUi.ShowToast("Champs requis", "Veuillez renseigner le code et le nom du vêtement.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            decimal? basePrice = decimal.TryParse(GarmentBasePriceBox.Text.Replace(" ", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed > 0m
                ? parsed : null;

            var req = new UpsertCatalogGarmentRequest(
                GarmentCodeBox.Text.Trim().ToUpperInvariant(),
                GarmentNameBox.Text.Trim(),
                string.IsNullOrWhiteSpace(GarmentNameEnBox.Text) ? GarmentNameBox.Text.Trim() : GarmentNameEnBox.Text.Trim(),
                string.IsNullOrWhiteSpace(GarmentCategoryCombo.Text) ? "Hauts" : GarmentCategoryCombo.Text.Trim(),
                "Checkroom",
                GarmentActiveCheck.IsChecked == true,
                _selectedImagePayload,
                basePrice);

            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<CatalogService>().SaveGarmentAsync(_editingGarmentId, req));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Erreur catalogue", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Vêtement enregistré", $"{res.Value!.Name} et ses tarifs sont disponibles en caisse.", "success");
            OnNewGarmentClick(this, new RoutedEventArgs());
            await RefreshAsync();
        }, "SaveGarment", SaveGarmentBtn);
    }

    private void OnPriceSelected(object sender, SelectionChangedEventArgs e)
    {
        if (PricesGrid.SelectedItem is not CatalogPriceDto p) return;
        PriceAmountBox.Text = p.BasePrice.ToString("0", CultureInfo.InvariantCulture);
        if (PriceGarmentCombo.ItemsSource is IEnumerable<CatalogGarmentDto> gs)
            PriceGarmentCombo.SelectedItem = gs.FirstOrDefault(x => x.Id == p.GarmentTypeId);
        if (PriceServiceCombo.ItemsSource is IEnumerable<CatalogServiceDto> ss)
            PriceServiceCombo.SelectedItem = ss.FirstOrDefault(x => x.Id == p.ServiceTypeId);
    }

    private async void OnSavePriceClick(object sender, RoutedEventArgs e)
    {
        var g = PriceGarmentCombo.SelectedItem as CatalogGarmentDto;
        var s = PriceServiceCombo.SelectedItem as CatalogServiceDto;
        if (g is null || s is null) return;

        if (!decimal.TryParse(PriceAmountBox.Text.Replace(" ", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount < 0m)
        {
            DesktopUi.ShowToast("Tarif invalide", "Saisissez un montant FCFA positif.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<CatalogService>().SavePriceAsync(new UpsertCatalogPriceRequest(g.Id, s.Id, amount, true)));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Erreur tarif", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Tarif enregistré", $"{g.Name} · {s.Name} = {DesktopUi.FormatFcfa(amount)}", "success");
            await RefreshAsync();
        }, "SavePrice", SavePriceBtn);
    }

    private async void OnSavePromoClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(PromoCodeInput.Text) || string.IsNullOrWhiteSpace(PromoNameInput.Text))
        {
            DesktopUi.ShowToast("Champs requis", "Saisissez le code et le libellé de la promotion.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            decimal? pct = decimal.TryParse(PromoPercentInput.Text.Replace(",", "."), NumberStyles.Number, CultureInfo.InvariantCulture, out var p) && p > 0m ? p : null;
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<CatalogService>().SavePromotionAsync(null, new UpsertCatalogPromotionRequest(
                    PromoCodeInput.Text.Trim().ToUpperInvariant(),
                    PromoNameInput.Text.Trim(),
                    pct, null, null, null, null, true)));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Erreur promo", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Promotion créée", $"Code {res.Value!.Code} activé.", "success");
            PromoCodeInput.Text = string.Empty;
            PromoNameInput.Text = string.Empty;
            await RefreshAsync();
        }, "SavePromo", SavePromoBtn);
    }
}
