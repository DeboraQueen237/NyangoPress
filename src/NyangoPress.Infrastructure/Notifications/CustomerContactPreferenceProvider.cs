using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Customers;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Préférences réelles d'un client, lues dans ContactPreference (module Clients de Dev 2, lecture seule).
/// Règle du plan : un canal refusé par le client n'est JAMAIS utilisé.
/// « Désabonné de tout » = aucun canal autorisé.
/// Notifications:DisabledChannels (ex. ["WhatsApp"]) retire en plus un canal pas encore branché :
/// le client passe alors directement au canal suivant (SMS) au lieu d'un faux envoi.
/// </summary>
public sealed class CustomerContactPreferenceProvider(AppDbContext db, IConfiguration configuration) : IContactPreferenceProvider
{
    public async Task<ContactPreferences?> GetAsync(Guid customerId, CancellationToken ct = default)
    {
        // Passage par le client : fonctionne que ContactPreference soit une table à part ou un type « possédé ».
        var pref = await db.Set<Customer>().AsNoTracking()
            .Where(c => c.Id == customerId)
            .Select(c => c.ContactPreference)
            .FirstOrDefaultAsync(ct);

        var disabled = DisabledChannels(configuration);
        if (pref is null)
            return disabled.Count == 0 ? null : new ContactPreferences(disabled);

        return Map(pref.AllowWhatsApp, pref.AllowSms, pref.AllowEmail, pref.UnsubscribedAll, pref.PrimaryChannel.ToString(), disabled);
    }

    /// <summary>Traduction pure (testée) des cases cochées par le client en canaux refusés + canal préféré.</summary>
    public static ContactPreferences Map(bool allowWhatsApp, bool allowSms, bool allowEmail, bool unsubscribedAll,
        string? primaryChannel, IReadOnlySet<NotificationChannel> disabled)
    {
        var refused = new HashSet<NotificationChannel>(disabled);
        if (unsubscribedAll || !allowWhatsApp) refused.Add(NotificationChannel.WhatsApp);
        if (unsubscribedAll || !allowSms) refused.Add(NotificationChannel.Sms);
        if (unsubscribedAll || !allowEmail) refused.Add(NotificationChannel.Email);
        if (unsubscribedAll) refused.Add(NotificationChannel.InApp);

        NotificationChannel? preferred =
            Enum.TryParse<NotificationChannel>(primaryChannel, ignoreCase: true, out var p) && !refused.Contains(p) ? p : null;

        return new ContactPreferences(refused, preferred);
    }

    private static HashSet<NotificationChannel> DisabledChannels(IConfiguration configuration)
    {
        var result = new HashSet<NotificationChannel>();
        foreach (var child in configuration.GetSection("Notifications:DisabledChannels").GetChildren())
            if (Enum.TryParse<NotificationChannel>(child.Value, ignoreCase: true, out var c))
                result.Add(c);
        return result;
    }
}
