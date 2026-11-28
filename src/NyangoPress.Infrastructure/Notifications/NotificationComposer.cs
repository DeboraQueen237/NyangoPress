using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>Données nécessaires pour fabriquer un message de la table d'envoi.</summary>
public sealed record ComposeInput(
    string TemplateKey,
    NotificationChannel Channel,
    string Address,
    NotificationRecipient Recipient,
    IReadOnlyDictionary<string, string> Variables,
    string VariablesJson,
    NotificationPriority Priority,
    string? CorrelationId,
    DateTimeOffset? ScheduledFor,
    string? AttachmentKeys,
    bool AllowFallback,
    Guid? FallbackOfMessageId = null);

/// <summary>
/// Choisit le bon modèle (clé + canal + langue) et rend le texte final.
/// Ordre de recherche : canal demandé dans la langue du client, puis en français.
/// WhatsApp et in-app réutilisent le texte SMS s'ils n'ont pas de modèle propre.
/// </summary>
public sealed class NotificationComposer(AppDbContext db, ITemplateRenderer renderer, ILogger<NotificationComposer> logger)
{
    public async Task<NotificationMessage> ComposeAsync(ComposeInput input, CancellationToken ct)
    {
        var language = NotificationRules.NormalizeLanguage(input.Recipient.Language);
        var scheduledFor = input.ScheduledFor?.ToUniversalTime(); // PostgreSQL (timestamptz) exige l'UTC

        var templates = await db.Set<NotificationTemplate>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(t => t.Key == input.TemplateKey && t.IsActive && !t.IsDeleted)
            .ToListAsync(ct);

        var message = new NotificationMessage
        {
            TemplateKey = input.TemplateKey,
            Channel = input.Channel,
            Language = language,
            CustomerId = input.Recipient.CustomerId,
            UserId = input.Recipient.UserId,
            RecipientName = NotificationRules.Truncate(input.Recipient.Name, 200)!,
            RecipientAddress = input.Address,
            RecipientEmail = input.Recipient.Email,
            RecipientPhone = input.Recipient.Phone,
            VariablesJson = input.VariablesJson,
            AttachmentKeys = input.AttachmentKeys,
            Priority = input.Priority,
            CorrelationId = input.CorrelationId,
            ScheduledFor = scheduledFor,
            NextAttemptAt = scheduledFor ?? DateTimeOffset.UtcNow,
            AllowFallback = input.AllowFallback,
            FallbackOfMessageId = input.FallbackOfMessageId,
            Status = NotificationStatus.Pending,
            Body = string.Empty
        };

        var template = Pick(templates, input.Channel, language);
        if (template is null)
        {
            message.Status = NotificationStatus.Failed;
            message.NextAttemptAt = null;
            message.Body = "(modèle introuvable)";
            message.LastError = $"Modèle introuvable : {input.TemplateKey} / {input.Channel} / {language}.";
            logger.LogError("Modèle de notification introuvable : {TemplateKey} / {Channel} / {Language}.",
                input.TemplateKey, input.Channel, language);
            return message;
        }

        var body = renderer.Render(template.Body, input.Variables);
        message.Body = NotificationRules.Truncate(body.Text, 4000)!;

        var subjectTemplate = template.Subject
            ?? (input.Channel == NotificationChannel.InApp ? Pick(templates, NotificationChannel.Email, language)?.Subject : null);
        if (subjectTemplate is not null)
            message.Subject = NotificationRules.Truncate(renderer.Render(subjectTemplate, input.Variables).Text, 200);

        if (body.MissingVariables.Count > 0)
            logger.LogWarning("Variables manquantes pour {TemplateKey} : {Missing}.",
                input.TemplateKey, string.Join(", ", body.MissingVariables));

        return message;
    }

    private static NotificationTemplate? Pick(List<NotificationTemplate> templates, NotificationChannel channel, string language)
    {
        NotificationChannel[] channels = channel switch
        {
            NotificationChannel.WhatsApp => [NotificationChannel.WhatsApp, NotificationChannel.Sms],
            NotificationChannel.InApp => [NotificationChannel.InApp, NotificationChannel.Sms],
            _ => [channel]
        };

        foreach (var c in channels)
            foreach (var lang in new[] { language, NotificationRules.DefaultLanguage }.Distinct())
            {
                var found = templates.FirstOrDefault(t => t.Channel == c && t.Language == lang);
                if (found is not null) return found;
            }

        return null;
    }
}
