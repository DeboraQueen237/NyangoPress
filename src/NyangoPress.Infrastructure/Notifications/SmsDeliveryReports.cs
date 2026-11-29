using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Accusés de réception SMS envoyés par Africa's Talking (webhook « Delivery Reports »).
/// Success → Delivered ; Failed / Rejected / AbsentSubscriber / Expired → Failed ;
/// statuts intermédiaires (Sent, Submitted, Buffered) → rien à changer.
/// </summary>
public sealed class SmsDeliveryReports(AppDbContext db, ILogger<SmsDeliveryReports> logger)
{
    public enum Outcome { Delivered, Failed, InProgress, Unknown }

    public static Outcome Classify(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "success" => Outcome.Delivered,
        "failed" or "rejected" or "absentsubscriber" or "expired" => Outcome.Failed,
        "sent" or "submitted" or "buffered" => Outcome.InProgress,
        _ => Outcome.Unknown
    };

    /// <returns>Faux si aucun message ne correspond à cet identifiant.</returns>
    public async Task<bool> ApplyAsync(string providerMessageId, string? status, string? failureReason, CancellationToken ct)
    {
        var message = await db.Set<NotificationMessage>().IgnoreQueryFilters()
            .FirstOrDefaultAsync(m => m.ProviderMessageId == providerMessageId && m.Channel == NotificationChannel.Sms, ct);
        if (message is null)
        {
            logger.LogWarning("Accusé SMS pour un message inconnu ({ProviderMessageId}).", providerMessageId);
            return false;
        }

        switch (Classify(status))
        {
            case Outcome.Delivered:
                message.Status = NotificationStatus.Delivered;
                message.DeliveredAt = DateTimeOffset.UtcNow;
                break;
            case Outcome.Failed when message.Status != NotificationStatus.Delivered:
                message.Status = NotificationStatus.Failed;
                message.LastError = NotificationRules.Truncate($"Non remis ({status}) : {failureReason}", 2000);
                logger.LogWarning("SMS {MessageId} non remis : {Status} {Reason}", message.Id, status, failureReason);
                break;
            default:
                return true;
        }

        await db.SaveChangesAsync(ct);
        return true;
    }
}
