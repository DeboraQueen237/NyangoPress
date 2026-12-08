using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Orders;
using NyangoPress.Desktop.Services;
using NyangoPress.Shared.Customers;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Desktop.Views;

public partial class DashboardView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record DashboardOrderRow(
        Guid Id,
        string TicketNumber,
        string CustomerName,
        string ItemsSummary,
        string StatusLabel,
        string TotalDisplay,
        string BalanceDisplay);

    public DashboardView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var session = DesktopUi.Host.Session;
        WelcomeTitleText.Text = $"Bonjour {session.FullName} — NyangoPress Royal Atelier";

        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var ordersSvc = sp.GetRequiredService<IOrderService>();
            var customersSvc = sp.GetRequiredService<ICustomerService>();
            var stockSvc = sp.GetRequiredService<IStockService>();

            var orders = await ordersSvc.SearchAsync(new OrderQueryParams(Page: 1, PageSize: 100));
            var customers = await customersSvc.SearchAsync(new CustomerQueryParams(Page: 1, PageSize: 1));
            var racks = await ordersSvc.GetStorageLocationsAsync();
            var unassigned = await ordersSvc.GetUnassignedStorageItemsAsync();
            var lowStock = await stockSvc.GetProductsAsync(onlyBelowThreshold: true);

            return (orders, customersCount: customers.TotalCount, racks, unassignedCount: unassigned.Count, lowStockCount: lowStock.Count);
        });

        var items = data.orders.Items;
        var readyCount = items.Count(o => o.Status is OrderStatus.Ready or OrderStatus.PartiallyReady);
        var paidTotal = items.Where(o => o.Status != OrderStatus.Cancelled).Sum(o => o.PaidFcfa);
        var balanceTotal = items.Where(o => o.Status != OrderStatus.Cancelled).Sum(o => o.BalanceFcfa);
        var occupiedRacks = data.racks.Count(r => r.IsOccupied);

        KpiOrdersText.Text = data.orders.TotalCount.ToString();
        KpiReadyOrdersText.Text = $"{readyCount} prête(s) au retrait";
        KpiRevenueText.Text = DesktopUi.FormatFcfa(paidTotal);
        KpiBalanceText.Text = $"Reste à encaisser : {DesktopUi.FormatFcfa(balanceTotal)}";
        KpiStorageText.Text = $"{occupiedRacks} / {data.racks.Count}";
        KpiUnassignedText.Text = $"{data.unassignedCount} vêtement(s) à ranger";
        KpiCustomersText.Text = data.customersCount.ToString();
        KpiLowStockText.Text = $"{data.lowStockCount} produit(s) sous seuil";

        RecentOrdersGrid.ItemsSource = items.Take(12).Select(o => new DashboardOrderRow(
            o.Id,
            o.TicketNumber,
            o.CustomerName,
            $"{o.ReadyItemsCount}/{o.ItemsCount}",
            DesktopUi.OrderStatusLabel(o.Status),
            DesktopUi.FormatFcfa(o.TotalFcfa),
            DesktopUi.FormatFcfa(o.BalanceFcfa))).ToList();
    }

    private void OnGoPosClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("pos");
    private void OnGoOrdersClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("orders");
    private void OnGoProductionClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("production");
    private void OnGoStorageClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("storage");
    private void OnGoDeliveryClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("delivery");
    private void OnGoCatalogClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("catalog");
    private void OnGoNotificationsClick(object sender, RoutedEventArgs e) => DesktopUi.Navigate("notifications");
}
