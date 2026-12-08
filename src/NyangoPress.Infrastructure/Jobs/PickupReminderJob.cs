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
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Messages de retrait au client (commandes à retirer en agence) :
/// - « commande prête » dès qu'une commande passe à Ready (vérification toutes les 5 minutes) ;
/// - rappels J-2, J-1 et jour J avant la fin de la garde gratuite (chaque matin).
/// Lit directement les commandes de Dev 2 (lecture seule) : rien n'est perdu si un événement manque.
/// Chaque message a un CorrelationId : relancer la tâche n'envoie jamais deux fois le même message.
/// </summary>
public sealed class PickupReminderJob(
    AppDbContext db,
    INotificationService notifications,
    JobClock clock,
    IOptions<JobsOptions> options,
    ILogger<PickupReminderJob> logger)
{
    /// <summary>On ne prévient plus « prête » au-delà de ce délai (évite d'écrire pour de vieilles commandes au démarrage).</summary>
    private static readonly TimeSpan ReadyNoticeWindow = TimeSpan.FromDays(2);

    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 1)]
    public async Task SendReadyNoticesAsync(CancellationToken ct)
    {
        var o = options.Value;
        var since = DateTimeOffset.UtcNow - ReadyNoticeWindow;

        var candidates = await WaitingForPickup()
            .Select(x => new OrderToNotify(x.Id, x.TicketNumber, x.ReadyAt!.Value, x.Customer!.Id, x.Customer.FullName, x.Customer.Email, x.Customer.Phone,
                PickupReminderJob.Language((PreferredLanguage?)x.Customer.ContactPreference.PreferredLanguage)))
            .ToListAsync(ct);

        var orders = candidates.Where(x => x.ReadyAt >= since).ToList();

        var sent = 0;
        foreach (var order in orders)
        {
            var receipt = await notifications.SendAsync(new NotificationRequest
            {
                TemplateKey = NotificationTemplateKeys.OrderReady,
                Recipient = Recipient(order, o),
                Variables = new Dictionary<string, string>
                {
                    ["CustomerName"] = order.CustomerName,
                    ["TicketNumber"] = order.TicketNumber,
                    ["BranchName"] = o.BranchName,
                    ["OpeningHours"] = o.OpeningHours
                },
                Priority = NotificationPriority.High,
                CorrelationId = $"order:{order.OrderId}:ready"
            }, ct);
            if (receipt.Queued) sent++;
        }

        if (sent > 0) logger.LogInformation("{Count} message(s) « commande prête » mis en file.", sent);
    }

    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 1)]
    public async Task SendPickupRemindersAsync(CancellationToken ct)
    {
        var o = options.Value;
        var today = clock.Today;
        var maxLeft = o.PickupReminderDaysLeft.DefaultIfEmpty(0).Max();
        // Seules les commandes prêtes depuis assez longtemps pour être dans la fenêtre des rappels.
        var oldestReady = DateTimeOffset.UtcNow.AddDays(-(o.FreeStorageDays + 1));
        var newestReady = DateTimeOffset.UtcNow.AddDays(-(o.FreeStorageDays - maxLeft - 1));

        var candidates = await WaitingForPickup()
            .Select(x => new OrderToNotify(x.Id, x.TicketNumber, x.ReadyAt!.Value, x.Customer!.Id, x.Customer.FullName, x.Customer.Email, x.Customer.Phone,
                PickupReminderJob.Language((PreferredLanguage?)x.Customer.ContactPreference.PreferredLanguage)))
            .ToListAsync(ct);

        var orders = candidates.Where(x => x.ReadyAt >= oldestReady && x.ReadyAt <= newestReady).ToList();

        var sent = 0;
        foreach (var order in orders)
        {
            var daysLeft = ReminderSchedule.PickupDaysLeft(clock.LocalDate(order.ReadyAt), today, o.FreeStorageDays, o.PickupReminderDaysLeft);
            if (daysLeft is null) continue;

            var receipt = await notifications.SendAsync(new NotificationRequest
            {
                TemplateKey = NotificationTemplateKeys.PickupReminder,
                Recipient = Recipient(order, o),
                Variables = new Dictionary<string, string>
                {
                    ["CustomerName"] = order.CustomerName,
                    ["TicketNumber"] = order.TicketNumber,
                    ["DaysLeft"] = daysLeft.Value.ToString(CultureInfo.InvariantCulture),
                    ["BranchName"] = o.BranchName
                },
                CorrelationId = $"order:{order.OrderId}:pickup-reminder:J-{daysLeft.Value}"
            }, ct);
            if (receipt.Queued) sent++;
        }

        if (sent > 0) logger.LogInformation("{Count} rappel(s) de retrait mis en file.", sent);
    }

    /// <summary>Commandes prêtes, à retirer en agence, pas encore retirées.</summary>
    private IQueryable<Order> WaitingForPickup() => db.Set<Order>().AsNoTracking()
        .Where(x => x.Status == OrderStatus.Ready
                    && x.DeliveryOption == DeliveryOption.StorePickup
                    && x.PickedUpAt == null
                    && x.ReadyAt != null
                    && x.Customer != null);

    internal static NotificationRecipient Recipient(OrderToNotify order, JobsOptions o)
        => NotificationRecipient.ForCustomer(order.CustomerId, order.CustomerName, order.Email,
            ReminderSchedule.ToE164(order.Phone, o.DefaultCountryCode), order.Language);

    /// <summary>Langue choisie par le client (Fr / En) → "fr" / "en" ; statique pour être appelée dans la projection EF.</summary>
    public static string Language(PreferredLanguage? language) => NotificationRules.NormalizeLanguage(language?.ToString());
}

/// <summary>Données minimales lues pour écrire au client (pas d'entité complète en mémoire).</summary>
public sealed record OrderToNotify(
    Guid OrderId, string TicketNumber, DateTimeOffset ReadyAt,
    Guid CustomerId, string CustomerName, string? Email, string? Phone, string Language = "fr");
