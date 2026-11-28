using NyangoPress.Domain.Notifications;

namespace NyangoPress.Application.Notifications;

/// <summary>Canal retenu pour un envoi, avec l'adresse à utiliser.</summary>
public sealed record ResolvedChannel(NotificationChannel Channel, string Address, bool AllowFallback);

/// <summary>
/// Règles de choix des canaux (logique pure, sans base de données, entièrement testable) :
/// 1. Un canal refusé par le client n'est JAMAIS utilisé, même s'il est demandé explicitement.
/// 2. Canaux demandés explicitement : on les utilise tous (sans secours automatique).
/// 3. Client sans canal demandé : UN canal principal (préféré, sinon WhatsApp → SMS → e-mail),
///    puis bascule vers le suivant en cas d'échec.
/// 4. Employé ou contact direct (fournisseur) : in-app + e-mail ; SMS si aucun des deux n'est possible.
/// </summary>
public static class NotificationChannelResolver
{
    public static readonly IReadOnlyList<NotificationChannel> CustomerFallbackChain =
        [NotificationChannel.WhatsApp, NotificationChannel.Sms, NotificationChannel.Email];

    public static string? AddressFor(NotificationChannel channel, NotificationRecipient recipient) => channel switch
    {
        NotificationChannel.Email => Blank(recipient.Email),
        NotificationChannel.Sms or NotificationChannel.WhatsApp => Blank(recipient.Phone),
        NotificationChannel.InApp => recipient.UserId?.ToString(),
        _ => null
    };

    public static IReadOnlyList<ResolvedChannel> Resolve(NotificationRequest request, ContactPreferences? preferences)
    {
        var recipient = request.Recipient;
        var refused = preferences?.RefusedChannels ?? new HashSet<NotificationChannel>();

        bool Usable(NotificationChannel c) => !refused.Contains(c) && AddressFor(c, recipient) is not null;
        ResolvedChannel Make(NotificationChannel c, bool fallback) => new(c, AddressFor(c, recipient)!, fallback);

        // 2. Canaux explicites
        if (request.Channels is { Count: > 0 })
            return request.Channels.Distinct().Where(Usable).Select(c => Make(c, false)).ToList();

        // 4. Employé ou contact direct
        if (recipient.CustomerId is null)
        {
            var list = new List<ResolvedChannel>();
            if (Usable(NotificationChannel.InApp)) list.Add(Make(NotificationChannel.InApp, false));
            if (Usable(NotificationChannel.Email)) list.Add(Make(NotificationChannel.Email, false));
            if (list.Count == 0 && Usable(NotificationChannel.Sms)) list.Add(Make(NotificationChannel.Sms, false));
            return list;
        }

        // 3. Client : un canal principal + secours
        var order = new List<NotificationChannel>();
        if (preferences?.PreferredChannel is { } preferred) order.Add(preferred);
        order.AddRange(CustomerFallbackChain.Where(c => !order.Contains(c)));

        foreach (var channel in order)
            if (Usable(channel))
                return [Make(channel, true)];

        return [];
    }

    /// <summary>Canal de secours suivant après un échec, ou null si tout a été essayé.</summary>
    public static NotificationChannel? NextFallback(
        NotificationChannel failed,
        NotificationRecipient recipient,
        ContactPreferences? preferences,
        IReadOnlyCollection<NotificationChannel> alreadyTried)
    {
        var refused = preferences?.RefusedChannels ?? new HashSet<NotificationChannel>();
        var start = CustomerFallbackChain.ToList().IndexOf(failed) + 1; // -1 + 1 = 0 si le canal n'est pas dans la chaîne

        for (var i = start; i < CustomerFallbackChain.Count; i++)
        {
            var candidate = CustomerFallbackChain[i];
            if (candidate == failed || alreadyTried.Contains(candidate) || refused.Contains(candidate)) continue;
            if (AddressFor(candidate, recipient) is null) continue;
            return candidate;
        }
        return null;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
