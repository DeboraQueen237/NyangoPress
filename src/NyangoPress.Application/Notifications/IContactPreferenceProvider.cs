using NyangoPress.Domain.Notifications;

namespace NyangoPress.Application.Notifications;

/// <summary>
/// Préférences de contact d'un client (canaux refusés, canal préféré).
/// Les données appartiennent au module Clients (Dev 2, entité ContactPreference) :
/// l'implémentation réelle sera branchée en J4 avec Debora. En attendant, aucun canal n'est refusé.
/// </summary>
public interface IContactPreferenceProvider
{
    Task<ContactPreferences?> GetAsync(Guid customerId, CancellationToken ct = default);
}

public sealed record ContactPreferences(
    IReadOnlySet<NotificationChannel> RefusedChannels,
    NotificationChannel? PreferredChannel = null)
{
    public static ContactPreferences None { get; } = new(new HashSet<NotificationChannel>());
}

/// <summary>Implémentation par défaut : aucune préférence connue.</summary>
public sealed class NoContactPreferenceProvider : IContactPreferenceProvider
{
    public Task<ContactPreferences?> GetAsync(Guid customerId, CancellationToken ct = default)
        => Task.FromResult<ContactPreferences?>(null);
}
