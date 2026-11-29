using System.Text.Json;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Implémentation réelle de INotificationService (J2).
/// SendAsync n'envoie rien lui-même : il écrit les messages dans la table d'envoi (outbox),
/// enregistre (SaveChanges) puis demande à Hangfire de les traiter. Il ne lève pas d'exception
/// pour un problème d'envoi : l'erreur est journalisée et un reçu vide est renvoyé.
/// </summary>
public sealed class NotificationService(
    AppDbContext db,
    NotificationComposer composer,
    IContactPreferenceProvider preferences,
    IBackgroundJobClient jobs,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task<NotificationReceipt> SendAsync(NotificationRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TemplateKey);

        try
        {
            var prefs = request.Recipient.CustomerId is { } customerId
                ? await preferences.GetAsync(customerId, ct)
                : null;

            var resolved = NotificationChannelResolver.Resolve(request, prefs);
            if (resolved.Count == 0)
            {
                logger.LogWarning("Aucun canal utilisable pour {TemplateKey} (destinataire {Name}).",
                    request.TemplateKey, request.Recipient.Name);
                return NotificationReceipt.Empty;
            }

            // Anti-doublon : un événement rejoué avec le même CorrelationId ne repart pas.
            if (request.CorrelationId is not null)
            {
                var existing = await db.Set<NotificationMessage>()
                    .IgnoreQueryFilters()
                    .Where(m => m.CorrelationId == request.CorrelationId && m.TemplateKey == request.TemplateKey)
                    .Select(m => new { m.Id, m.Channel })
                    .ToListAsync(ct);

                if (existing.Count > 0)
                {
                    logger.LogInformation("Notification {TemplateKey} déjà en file pour {CorrelationId} : ignorée.",
                        request.TemplateKey, request.CorrelationId);
                    return new NotificationReceipt(existing.Select(e => e.Id).ToList(), existing.Select(e => e.Channel).ToList());
                }
            }

            var variablesJson = JsonSerializer.Serialize(request.Variables);
            var attachmentKeys = request.Attachments.Count > 0
                ? string.Join(';', request.Attachments.Select(a => a.StorageKey))
                : null;

            var messages = new List<NotificationMessage>();
            foreach (var channel in resolved)
            {
                messages.Add(await composer.ComposeAsync(new ComposeInput(
                    request.TemplateKey, channel.Channel, channel.Address, request.Recipient,
                    request.Variables, variablesJson, request.Priority, request.CorrelationId,
                    request.ScheduledFor, attachmentKeys, channel.AllowFallback), ct));
            }

            db.Set<NotificationMessage>().AddRange(messages);
            await db.SaveChangesAsync(ct);

            if (request.ScheduledFor is null || request.ScheduledFor <= DateTimeOffset.UtcNow)
                TriggerProcessing();

            return new NotificationReceipt(messages.Select(m => m.Id).ToList(), messages.Select(m => m.Channel).ToList());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // On retire nos messages du suivi EF pour ne pas faire échouer le prochain SaveChanges de l'appelant.
            foreach (var entry in db.ChangeTracker.Entries<NotificationMessage>().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;

            logger.LogError(ex, "Impossible de mettre en file la notification {TemplateKey}.", request.TemplateKey);
            return NotificationReceipt.Empty;
        }
    }

    public async Task<int> CancelPendingAsync(string correlationId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        return await db.Set<NotificationMessage>()
            .IgnoreQueryFilters()
            .Where(m => m.CorrelationId == correlationId && m.Status == NotificationStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, NotificationStatus.Cancelled), ct);
    }

    /// <summary>Traitement immédiat. Si Hangfire est indisponible, le passage automatique (chaque minute) prendra le relais.</summary>
    private void TriggerProcessing()
    {
        try
        {
            jobs.Enqueue<OutboxProcessor>(p => p.ProcessPendingAsync(CancellationToken.None));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Impossible de déclencher l'envoi immédiat ; le passage planifié prendra le relais.");
        }
    }
}
