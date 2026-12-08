using System.Text.Json;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Notifications.Channels;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Job Hangfire qui vide la table d'envoi. Lancé chaque minute + juste après chaque SendAsync.
/// Garanties :
/// - un message n'est envoyé que par un seul processus (réservation atomique Pending → Sending) ;
/// - un message bloqué en « Sending » (serveur arrêté) est remis en file après 5 minutes ;
/// - échec temporaire : nouvelle tentative après 1, 5 puis 30 min ; ensuite canal de secours.
/// </summary>
public sealed class OutboxProcessor(
    AppDbContext db,
    IEnumerable<INotificationChannelSender> senders,
    NotificationComposer composer,
    IContactPreferenceProvider preferences,
    ILogger<OutboxProcessor> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 120)]
    [AutomaticRetry(Attempts = 0)] // les nouvelles tentatives sont gérées par nous, message par message
    public async Task ProcessPendingAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var messages = db.Set<NotificationMessage>().IgnoreQueryFilters();

        var stuckSending = await messages
            .AsNoTracking()
            .Where(m => m.Status == NotificationStatus.Sending)
            .Select(m => new { m.Id, m.NextAttemptAt })
            .ToListAsync(ct);

        var stuckIds = stuckSending
            .Where(m => m.NextAttemptAt.HasValue && m.NextAttemptAt.Value < now)
            .Select(m => m.Id)
            .ToList();

        if (stuckIds.Count > 0)
        {
            var recovered = await messages
                .Where(m => stuckIds.Contains(m.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, NotificationStatus.Pending), ct);
            if (recovered > 0)
                logger.LogWarning("{Count} message(s) bloqué(s) en cours d'envoi remis en file.", recovered);
        }

        var pendingCandidates = await messages
            .AsNoTracking()
            .Where(m => m.Status == NotificationStatus.Pending)
            .Select(m => new { m.Id, m.Priority, m.NextAttemptAt })
            .ToListAsync(ct);

        var ids = pendingCandidates
            .Where(m => !m.NextAttemptAt.HasValue || m.NextAttemptAt.Value <= now)
            .OrderByDescending(m => m.Priority)
            .ThenBy(m => m.NextAttemptAt)
            .Select(m => m.Id)
            .Take(NotificationRules.BatchSize)
            .ToList();

        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            await ProcessOneAsync(id, ct);
            db.ChangeTracker.Clear();
        }
    }

    public async Task ProcessOneAsync(Guid messageId, CancellationToken ct)
    {
        DateTimeOffset? leaseUntil = DateTimeOffset.UtcNow + NotificationRules.SendingLease;

        // Réservation atomique : si un autre processus l'a déjà pris, on obtient 0 et on passe.
        var claimed = await db.Set<NotificationMessage>()
            .IgnoreQueryFilters()
            .Where(m => m.Id == messageId && m.Status == NotificationStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, NotificationStatus.Sending)
                .SetProperty(m => m.NextAttemptAt, leaseUntil), ct);
        if (claimed == 0) return;

        var message = await db.Set<NotificationMessage>().IgnoreQueryFilters().FirstAsync(m => m.Id == messageId, ct);
        var sender = senders.FirstOrDefault(s => s.Channel == message.Channel);

        ChannelSendResult result;
        try
        {
            result = sender is null
                ? ChannelSendResult.Permanent($"Aucun canal configuré pour {message.Channel}.")
                : await sender.SendAsync(message, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Erreur inattendue du canal {Channel} pour le message {MessageId}.", message.Channel, message.Id);
            result = ChannelSendResult.Transient(ex.Message);
        }

        var now = DateTimeOffset.UtcNow;
        message.AttemptCount++;
        db.Set<NotificationAttempt>().Add(new NotificationAttempt
        {
            NotificationMessageId = message.Id,
            BranchId = message.BranchId,
            AttemptNumber = message.AttemptCount,
            AttemptedAt = now,
            Succeeded = result.Succeeded,
            Error = NotificationRules.Truncate(result.Error, 2000),
            ProviderResponse = NotificationRules.Truncate(result.ProviderResponse, 2000)
        });

        if (result.Succeeded)
        {
            message.Status = result.IsDelivered ? NotificationStatus.Delivered : NotificationStatus.Sent;
            message.SentAt = now;
            message.DeliveredAt = result.IsDelivered ? now : null;
            message.ProviderMessageId = result.ProviderMessageId;
            message.NextAttemptAt = null;
            message.LastError = null;
        }
        else if (!result.IsPermanentFailure && message.AttemptCount < NotificationRules.MaxAttempts)
        {
            message.Status = NotificationStatus.Pending;
            message.NextAttemptAt = now.AddMinutes(NotificationRules.RetryDelaysMinutes[message.AttemptCount - 1]);
            message.LastError = NotificationRules.Truncate(result.Error, 2000);
        }
        else
        {
            message.Status = NotificationStatus.Failed;
            message.NextAttemptAt = null;
            message.LastError = NotificationRules.Truncate(result.Error, 2000);
            logger.LogWarning("Message {MessageId} ({Channel}) en échec définitif : {Error}", message.Id, message.Channel, result.Error);

            if (message.AllowFallback)
                await CreateFallbackAsync(message, ct);
        }

        // CancellationToken.None : le message est peut-être déjà parti, on doit enregistrer son statut quoi qu'il arrive.
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task CreateFallbackAsync(NotificationMessage failed, CancellationToken ct)
    {
        var rootId = failed.FallbackOfMessageId ?? failed.Id;
        var tried = await db.Set<NotificationMessage>()
            .IgnoreQueryFilters()
            .Where(m => m.Id == rootId || m.FallbackOfMessageId == rootId)
            .Select(m => m.Channel)
            .ToListAsync(ct);

        var recipient = new NotificationRecipient
        {
            CustomerId = failed.CustomerId,
            UserId = failed.UserId,
            Name = failed.RecipientName,
            Email = failed.RecipientEmail,
            Phone = failed.RecipientPhone,
            Language = failed.Language
        };

        var prefs = failed.CustomerId is { } customerId ? await preferences.GetAsync(customerId, ct) : null;
        var next = NotificationChannelResolver.NextFallback(failed.Channel, recipient, prefs, tried);
        if (next is null)
        {
            logger.LogError("Tous les canaux ont échoué pour {TemplateKey} (destinataire {Name}).", failed.TemplateKey, failed.RecipientName);
            return;
        }

        var variables = JsonSerializer.Deserialize<Dictionary<string, string>>(failed.VariablesJson) ?? new Dictionary<string, string>();
        var fallback = await composer.ComposeAsync(new ComposeInput(
            failed.TemplateKey, next.Value, NotificationChannelResolver.AddressFor(next.Value, recipient)!, recipient,
            variables, failed.VariablesJson, failed.Priority, failed.CorrelationId,
            ScheduledFor: null, failed.AttachmentKeys, AllowFallback: true, FallbackOfMessageId: rootId), ct);

        db.Set<NotificationMessage>().Add(fallback);
        logger.LogInformation("Bascule du message {MessageId} de {From} vers {To}.", failed.Id, failed.Channel, next.Value);
    }
}
