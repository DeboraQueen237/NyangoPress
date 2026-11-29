using System.Globalization;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Customers;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Relance des clients inactifs (message marketing), chaque lundi.
/// Seulement les clients ayant donné leur consentement marketing et non désabonnés.
/// « Dernière visite » = date de retrait prévue de leur dernière commande.
/// Un client est relancé au plus une fois par trimestre.
/// </summary>
public sealed class InactiveCustomersJob(
    AppDbContext db,
    INotificationService notifications,
    JobClock clock,
    IOptions<JobsOptions> options,
    ILogger<InactiveCustomersJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 1800)]
    [AutomaticRetry(Attempts = 1)]
    public async Task RunAsync(CancellationToken ct)
    {
        var o = options.Value;
        var now = DateTimeOffset.UtcNow;
        var inactiveSince = now.AddDays(-o.InactiveCustomerDays);
        var notOlderThan = now.AddDays(-o.InactiveCustomerMaxDays);

        var customers = await db.Set<Customer>().AsNoTracking()
            .Where(c => c.MergedIntoCustomerId == null
                        && c.ContactPreference.MarketingConsent
                        && !c.ContactPreference.UnsubscribedAll)
            .Select(c => new
            {
                c.Id,
                c.FullName,
                c.Email,
                c.Phone,
                Language = (PreferredLanguage?)c.ContactPreference.PreferredLanguage,
                LastVisit = c.Orders.Max(x => (DateTimeOffset?)x.PromisedAt)
            })
            .Where(c => c.LastVisit != null && c.LastVisit < inactiveSince && c.LastVisit > notOlderThan)
            .OrderBy(c => c.LastVisit)
            .Take(o.InactiveCustomerBatchSize)
            .ToListAsync(ct);

        var today = clock.Today;
        var quarter = $"{today.Year}-Q{(today.Month - 1) / 3 + 1}";
        var sent = 0;

        foreach (var c in customers)
        {
            var days = today.DayNumber - clock.LocalDate(c.LastVisit!.Value).DayNumber;
            var receipt = await notifications.SendAsync(new NotificationRequest
            {
                TemplateKey = NotificationTemplateKeys.InactiveCustomer,
                Recipient = NotificationRecipient.ForCustomer(c.Id, c.FullName, c.Email,
                    ReminderSchedule.ToE164(c.Phone, o.DefaultCountryCode), PickupReminderJob.Language(c.Language)),
                Variables = new Dictionary<string, string>
                {
                    ["CustomerName"] = c.FullName,
                    ["DaysSinceLastVisit"] = days.ToString(CultureInfo.InvariantCulture)
                },
                Priority = Domain.Notifications.NotificationPriority.Low,
                CorrelationId = $"customer:{c.Id}:inactive:{quarter}"
            }, ct);
            if (receipt.Queued) sent++;
        }

        if (sent > 0) logger.LogInformation("{Count} client(s) inactif(s) relancé(s).", sent);
    }
}
