using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Notifications;
using NyangoPress.Desktop.Services;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Customers;

namespace NyangoPress.Desktop.Views;

public partial class NotificationsView : System.Windows.Controls.UserControl, IRefreshableView
{
    public sealed record OutboxRowVm(
        string CreatedLabel,
        NotificationChannel Channel,
        string TemplateKey,
        string RecipientName,
        string RecipientAddress,
        NotificationStatus Status,
        string Body);

    public NotificationsView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            var custSvc = sp.GetRequiredService<ICustomerService>();

            var outbox = await db.Set<NotificationMessage>().AsNoTracking()
                .OrderByDescending(x => x.CreatedAt)
                .Take(120)
                .ToListAsync();

            var inApp = await db.Set<InAppNotification>().AsNoTracking()
                .OrderByDescending(x => x.CreatedAt)
                .Take(80)
                .ToListAsync();

            var templates = await db.Set<NotificationTemplate>().AsNoTracking()
                .OrderBy(x => x.Key).ThenBy(x => x.Channel).ThenBy(x => x.Language)
                .ToListAsync();

            var customers = await custSvc.SearchAsync(new CustomerQueryParams(Page: 1, PageSize: 200));

            return (outbox, inApp, templates, customers.Items);
        });

        OutboxGrid.ItemsSource = data.outbox.Select(m => new OutboxRowVm(
            m.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
            m.Channel,
            m.TemplateKey,
            m.RecipientName,
            m.RecipientAddress,
            m.Status,
            m.Body)).ToList();

        InAppGrid.ItemsSource = data.inApp;
        TemplatesGrid.ItemsSource = data.templates;
        CampaignCustomerCombo.ItemsSource = data.Items;
        if (data.Items.Count > 0 && CampaignCustomerCombo.SelectedItem is null)
            CampaignCustomerCombo.SelectedIndex = 0;
    }

    private async void OnRunJobsNowClick(object sender, RoutedEventArgs e)
    {
        await DesktopUi.RunSafeAsync(async () =>
        {
            await DesktopUi.Host.RunInScopeAsync(async sp =>
            {
                await sp.GetRequiredService<PickupReminderJob>().SendReadyNoticesAsync(CancellationToken.None);
                await sp.GetRequiredService<PickupReminderJob>().SendPickupRemindersAsync(CancellationToken.None);
                await sp.GetRequiredService<AbandonedOrdersJob>().RunAsync(CancellationToken.None);
                await sp.GetRequiredService<LowStockJob>().RunAsync(CancellationToken.None);
                await sp.GetRequiredService<EquipmentMaintenanceJob>().RunAsync(CancellationToken.None);
                await sp.GetRequiredService<OutboxProcessor>().ProcessPendingAsync(CancellationToken.None);
            });

            DesktopUi.ShowToast("Rappels exécutés", "Tous les jobs automatiques et la file Outbox ont été traités.", "success");
            await RefreshAsync();
        }, "RunNotificationJobs", RunJobsBtn);
    }

    private async void OnSendCampaignClick(object sender, RoutedEventArgs e)
    {
        if (CampaignCustomerCombo.SelectedItem is not CustomerSummaryDto cust) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var receipt = await DesktopUi.Host.RunInScopeAsync(async sp =>
            {
                var svc = sp.GetRequiredService<INotificationService>();
                var rec = await svc.SendAsync(new NotificationRequest
                {
                    TemplateKey = NotificationTemplateKeys.PromoCampaign,
                    Recipient = NotificationRecipient.ForCustomer(cust.Id, cust.FullName, cust.Email, cust.WhatsAppNumber ?? cust.Phone),
                    Variables = new Dictionary<string, string>
                    {
                        ["CustomerName"] = cust.FullName,
                        ["Title"] = "Offre spéciale NyangoPress",
                        ["Message"] = CampaignMessageBox.Text.Trim(),
                        ["PromoCode"] = "ROYAL15"
                    },
                    Priority = NotificationPriority.Normal
                });
                await sp.GetRequiredService<OutboxProcessor>().ProcessPendingAsync(CancellationToken.None);
                return rec;
            });

            DesktopUi.ShowToast(
                receipt.Queued ? "Notification expédiée" : "Aucun canal actif",
                receipt.Queued ? $"{receipt.MessageIds.Count} message(s) envoyé(s) à {cust.FullName}." : "Vérifiez les préférences de contact de ce client.",
                receipt.Queued ? "success" : "warning");
            await RefreshAsync();
        }, "SendCampaign", SendCampaignBtn);
    }
}
