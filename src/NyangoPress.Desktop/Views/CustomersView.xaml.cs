using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Desktop.Services;
using NyangoPress.Shared.Customers;

namespace NyangoPress.Desktop.Views;

public partial class CustomersView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record CustomerRowVm(
        Guid Id,
        string CustomerCode,
        string FullName,
        string TypeLabel,
        string Phone,
        int OrdersCount,
        int LoyaltyPoints);

    private CustomerDto? _editingCustomer;

    public CustomersView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var search = SearchBox.Text?.Trim();
        var page = await DesktopUi.Host.RunInScopeAsync(sp =>
            sp.GetRequiredService<ICustomerService>().SearchAsync(new CustomerQueryParams(search, null, Page: 1, PageSize: 200)));

        CustomersGrid.ItemsSource = page.Items.Select(c => new CustomerRowVm(
            c.Id,
            c.CustomerCode,
            c.FullName,
            c.CustomerType == CustomerType.Corporate ? "Entreprise" : "Particulier",
            c.Phone,
            c.OrdersCount,
            c.LoyaltyPoints)).ToList();
    }

    private async void OnCustomerSelected(object sender, SelectionChangedEventArgs e)
    {
        if (CustomersGrid.SelectedItem is not CustomerRowVm row) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var histRes = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<ICustomerService>().GetHistoryAsync(row.Id));

            if (!histRes.IsSuccess || histRes.Value is null) return;
            var c = histRes.Value.Customer;
            _editingCustomer = c;

            FormHeaderText.Text = $"Modifier — {c.CustomerCode}";
            TypeCombo.SelectedIndex = c.CustomerType == CustomerType.Corporate ? 1 : 0;
            LangCombo.SelectedIndex = c.ContactPreference.PreferredLanguage == PreferredLanguage.En ? 1 : 0;
            FullNameBox.Text = c.FullName;
            PhoneBox.Text = c.Phone;
            WhatsAppBox.Text = c.WhatsAppNumber ?? string.Empty;
            EmailBox.Text = c.Email ?? string.Empty;
            AddressBox.Text = c.Address ?? string.Empty;
            NotesBox.Text = c.Notes ?? string.Empty;

            AllowWhatsAppCheck.IsChecked = c.ContactPreference.AllowWhatsApp;
            AllowSmsCheck.IsChecked = c.ContactPreference.AllowSms;
            AllowEmailCheck.IsChecked = c.ContactPreference.AllowEmail;
            AllowMarketingCheck.IsChecked = c.ContactPreference.MarketingConsent;

            DeleteCustomerBtn.Visibility = Visibility.Visible;
            HistoryPanel.Visibility = Visibility.Visible;
            HistorySummaryText.Text = $"Historique ({histRes.Value.Orders.Count} cmd · Total {DesktopUi.FormatFcfa(histRes.Value.TotalSpentFcfa)} · {c.LoyaltyPoints} pts)";
            HistoryOrdersGrid.ItemsSource = histRes.Value.Orders;
        }, "LoadCustomerDetail");
    }

    private void OnNewCustomerClick(object sender, RoutedEventArgs e)
    {
        _editingCustomer = null;
        CustomersGrid.SelectedItem = null;
        FormHeaderText.Text = "Nouveau client";
        TypeCombo.SelectedIndex = 0;
        LangCombo.SelectedIndex = 0;
        FullNameBox.Text = string.Empty;
        PhoneBox.Text = string.Empty;
        WhatsAppBox.Text = string.Empty;
        EmailBox.Text = string.Empty;
        AddressBox.Text = string.Empty;
        NotesBox.Text = string.Empty;
        AllowWhatsAppCheck.IsChecked = true;
        AllowSmsCheck.IsChecked = true;
        AllowEmailCheck.IsChecked = true;
        AllowMarketingCheck.IsChecked = true;
        DeleteCustomerBtn.Visibility = Visibility.Collapsed;
        HistoryPanel.Visibility = Visibility.Collapsed;
    }

    private async void OnSaveCustomerClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FullNameBox.Text) || string.IsNullOrWhiteSpace(PhoneBox.Text))
        {
            DesktopUi.ShowToast("Champs obligatoires", "Le nom complet et le téléphone sont requis.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var type = TypeCombo.SelectedIndex == 1 ? CustomerType.Corporate : CustomerType.Individual;
            var lang = LangCombo.SelectedIndex == 1 ? PreferredLanguage.En : PreferredLanguage.Fr;
            var allowWa = AllowWhatsAppCheck.IsChecked == true;
            var allowSms = AllowSmsCheck.IsChecked == true;
            var allowMail = AllowEmailCheck.IsChecked == true;
            var marketing = AllowMarketingCheck.IsChecked == true;

            if (_editingCustomer is null)
            {
                var req = new CreateCustomerRequest(
                    type,
                    FullNameBox.Text.Trim(),
                    PhoneBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(WhatsAppBox.Text) ? PhoneBox.Text.Trim() : WhatsAppBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(EmailBox.Text) ? null : EmailBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(AddressBox.Text) ? null : AddressBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(NotesBox.Text) ? null : NotesBox.Text.Trim(),
                    lang,
                    allowWa,
                    allowSms,
                    allowMail,
                    marketing,
                    IgnoreDuplicateWarning: true);

                var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                    sp.GetRequiredService<ICustomerService>().CreateAsync(req));
                if (!res.IsSuccess)
                {
                    DesktopUi.ShowToast("Erreur création", res.Error.Message, "error");
                    return;
                }
                DesktopUi.ShowToast("Client créé", $"{res.Value!.FullName} ({res.Value.CustomerCode}) enregistré.", "success");
            }
            else
            {
                var req = new UpdateCustomerRequest(
                    type,
                    FullNameBox.Text.Trim(),
                    PhoneBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(WhatsAppBox.Text) ? null : WhatsAppBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(EmailBox.Text) ? null : EmailBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(AddressBox.Text) ? null : AddressBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(NotesBox.Text) ? null : NotesBox.Text.Trim(),
                    _editingCustomer.RowVersion);

                var res = await DesktopUi.Host.RunInScopeAsync(async sp =>
                {
                    var svc = sp.GetRequiredService<ICustomerService>();
                    var upd = await svc.UpdateAsync(_editingCustomer.Id, req);
                    if (!upd.IsSuccess) return upd;
                    var primary = allowWa ? ContactChannel.WhatsApp : allowSms ? ContactChannel.Sms : ContactChannel.Email;
                    return await svc.UpdatePreferencesAsync(_editingCustomer.Id, new UpdateContactPreferenceRequest(
                        allowWa, allowSms, allowMail, marketing, false, lang, primary));
                });

                if (!res.IsSuccess)
                {
                    DesktopUi.ShowToast("Erreur modification", res.Error.Message, "error");
                    return;
                }
                DesktopUi.ShowToast("Client mis à jour", $"{res.Value!.FullName} actualisé.", "success");
            }

            OnNewCustomerClick(this, new RoutedEventArgs());
            await RefreshAsync();
        }, "SaveCustomer", SaveCustomerBtn);
    }

    private async void OnDeleteCustomerClick(object sender, RoutedEventArgs e)
    {
        if (_editingCustomer is null) return;
        var confirm = System.Windows.MessageBox.Show(
            $"Supprimer le client {_editingCustomer.FullName} ?",
            "Confirmation",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<ICustomerService>().DeleteAsync(_editingCustomer.Id));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Suppression impossible", res.Error.Message, "error");
                return;
            }
            DesktopUi.ShowToast("Client supprimé", "Fiche archivée avec succès.", "warning");
            OnNewCustomerClick(this, new RoutedEventArgs());
            await RefreshAsync();
        }, "DeleteCustomer", DeleteCustomerBtn);
    }

    private async void OnSearchClick(object sender, RoutedEventArgs e)
        => await DesktopUi.RunSafeAsync(RefreshAsync, "SearchCustomers");

    private async void OnSearchKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            await DesktopUi.RunSafeAsync(RefreshAsync, "SearchCustomersEnter");
    }
}
