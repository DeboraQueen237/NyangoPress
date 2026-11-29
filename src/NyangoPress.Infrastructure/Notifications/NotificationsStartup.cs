using NyangoPress.Infrastructure.Jobs;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Notifications.Seed;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Au démarrage de l'application (sans toucher Program.cs) :
/// 1. enregistre le passage automatique de l'OutboxProcessor chaque minute ;
/// 2. insère les modèles FR/EN manquants (sans jamais écraser ceux modifiés par le manager).
/// Une erreur ici (ex. migration pas encore appliquée) est journalisée mais n'empêche pas l'appli de démarrer.
/// </summary>
public sealed class NotificationsStartup(
    IServiceScopeFactory scopes,
    IRecurringJobManager recurringJobs,
    JobClock clock,
    ILogger<NotificationsStartup> logger) : IHostedService
{
    public const string OutboxJobId = "notifications-outbox";

    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            recurringJobs.AddOrUpdate<OutboxProcessor>(
                OutboxJobId,
                p => p.ProcessPendingAsync(CancellationToken.None),
                Cron.Minutely(),
                new RecurringJobOptions());

            // Tâches de Dev 5 (J4). Heures exprimées dans le fuseau de Jobs:TimeZone (Cameroun par défaut).
            var local = new RecurringJobOptions { TimeZone = clock.Zone };
            recurringJobs.AddOrUpdate<PickupReminderJob>("orders-ready-notices",
                j => j.SendReadyNoticesAsync(CancellationToken.None), "*/5 * * * *", local);
            recurringJobs.AddOrUpdate<PickupReminderJob>("orders-pickup-reminders",
                j => j.SendPickupRemindersAsync(CancellationToken.None), "0 9 * * *", local);
            recurringJobs.AddOrUpdate<AbandonedOrdersJob>("orders-abandoned",
                j => j.RunAsync(CancellationToken.None), "0 10 * * *", local);
            recurringJobs.AddOrUpdate<LowStockJob>("stock-low-daily",
                j => j.RunAsync(CancellationToken.None), "0 8 * * *", local);
            recurringJobs.AddOrUpdate<EquipmentMaintenanceJob>("equipment-maintenance",
                j => j.RunAsync(CancellationToken.None), "15 8 * * *", local);
            recurringJobs.AddOrUpdate<InactiveCustomersJob>("customers-inactive",
                j => j.RunAsync(CancellationToken.None), "0 10 * * 1", local); // lundi 10 h
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Impossible d'enregistrer les jobs récurrents de Dev 5.");
        }

        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var existing = (await db.Set<NotificationTemplate>()
                    .IgnoreQueryFilters()
                    .Select(t => new { t.Key, t.Channel, t.Language })
                    .ToListAsync(ct))
                .Select(t => (t.Key, t.Channel, t.Language))
                .ToHashSet();

            var missing = DefaultNotificationTemplates.All()
                .Where(t => !existing.Contains((t.Key, t.Channel, t.Language)))
                .ToList();

            if (missing.Count > 0)
            {
                db.Set<NotificationTemplate>().AddRange(missing);
                await db.SaveChangesAsync(ct);
                logger.LogInformation("{Count} modèle(s) de notification ajouté(s).", missing.Count);
            }

            await UpgradeUnmodifiedTemplatesAsync(db, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Insertion des modèles de notification impossible (migration appliquée ?).");
        }
    }

    /// <summary>Met à jour les modèles par défaut dont le texte a changé, sauf s'ils ont été personnalisés.</summary>
    private async Task UpgradeUnmodifiedTemplatesAsync(AppDbContext db, CancellationToken ct)
    {
        var defaults = DefaultNotificationTemplates.All().ToList();
        var keys = DefaultNotificationTemplates.PreviousBodies.Select(p => p.Key).Distinct().ToList();
        var candidates = await db.Set<NotificationTemplate>().IgnoreQueryFilters()
            .Where(t => keys.Contains(t.Key))
            .ToListAsync(ct);

        var upgraded = 0;
        foreach (var template in candidates)
        {
            var wasOldDefault = DefaultNotificationTemplates.PreviousBodies.Any(p =>
                p.Key == template.Key && p.Language == template.Language && p.OldBody == template.Body);
            if (!wasOldDefault) continue;

            var current = defaults.FirstOrDefault(d =>
                d.Key == template.Key && d.Channel == template.Channel && d.Language == template.Language);
            if (current is null || current.Body == template.Body) continue;

            template.Body = current.Body;
            upgraded++;
        }

        if (upgraded > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("{Count} modèle(s) de notification mis à jour vers le nouveau texte.", upgraded);
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
