using System.Globalization;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Customers;
using NyangoPress.Domain.Delivery;
using NyangoPress.Domain.Notifications;
using NyangoPress.Domain.Orders;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Relances des commandes non retirées (RG-06), chaque matin :
/// relances à J+14 et J+30 après « prête », puis dernier avis à J+60 annonçant la date limite (J+90)
/// après laquelle les articles sont déclarés non réclamés (enchères, module de Dev 2).
/// Les délais se règlent dans la section "Jobs".
/// </summary>
public sealed class AbandonedOrdersJob(
    AppDbContext db,
    INotificationService notifications,
    JobClock clock,
    IOptions<JobsOptions> options,
    ILogger<AbandonedOrdersJob> logger)
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    [DisableConcurrentExecution(timeoutInSeconds: 900)]
    [AutomaticRetry(Attempts = 1)]
    public async Task RunAsync(CancellationToken ct)
    {
        var o = options.Value;
        var firstStep = o.AbandonmentReminderDays.DefaultIfEmpty(o.AbandonmentFinalNoticeDay).Min();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-firstStep);
        var today = clock.Today;

        var candidates = await db.Set<Order>().AsNoTracking()
            .Where(x => x.Status == OrderStatus.Ready
                        && x.DeliveryOption == DeliveryOption.StorePickup
                        && x.PickedUpAt == null
                        && x.ReadyAt != null
                        && x.Customer != null)
            .Select(x => new OrderToNotify(x.Id, x.TicketNumber, x.ReadyAt!.Value, x.Customer!.Id, x.Customer.FullName, x.Customer.Email, x.Customer.Phone,
                PickupReminderJob.Language((PreferredLanguage?)x.Customer.ContactPreference.PreferredLanguage)))
            .ToListAsync(ct);

        var orders = candidates.Where(x => x.ReadyAt <= cutoff).ToList();

        var sent = 0;
        foreach (var order in orders)
        {
            var readyDate = clock.LocalDate(order.ReadyAt);
            var (kind, step) = ReminderSchedule.AbandonmentStep(readyDate, today, o.AbandonmentReminderDays, o.AbandonmentFinalNoticeDay);

            NotificationRequest? request = kind switch
            {
                ReminderSchedule.AbandonmentKind.Reminder => new NotificationRequest
                {
                    TemplateKey = NotificationTemplateKeys.OrderAbandoned,
                    Recipient = PickupReminderJob.Recipient(order, o),
                    Variables = new Dictionary<string, string>
                    {
                        ["CustomerName"] = order.CustomerName,
                        ["TicketNumber"] = order.TicketNumber,
                        ["DaysSinceReady"] = (today.DayNumber - readyDate.DayNumber).ToString(CultureInfo.InvariantCulture),
                        ["BranchName"] = o.BranchName
                    },
                    CorrelationId = $"order:{order.OrderId}:abandoned:{step}"
                },
                ReminderSchedule.AbandonmentKind.FinalNotice => new NotificationRequest
                {
                    TemplateKey = NotificationTemplateKeys.OrderAbandonedFinal,
                    Recipient = PickupReminderJob.Recipient(order, o),
                    Variables = new Dictionary<string, string>
                    {
                        ["CustomerName"] = order.CustomerName,
                        ["TicketNumber"] = order.TicketNumber,
                        ["Deadline"] = readyDate.AddDays(o.AbandonmentDeadlineDays).ToString("dd/MM/yyyy", Fr)
                    },
                    Priority = NotificationPriority.High,
                    CorrelationId = $"order:{order.OrderId}:abandoned-final"
                },
                _ => null
            };

            if (request is null) continue;
            if ((await notifications.SendAsync(request, ct)).Queued) sent++;
        }

        if (sent > 0) logger.LogInformation("{Count} relance(s) d'abandon mise(s) en file.", sent);
    }
}
