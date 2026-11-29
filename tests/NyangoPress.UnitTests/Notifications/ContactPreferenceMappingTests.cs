using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Notifications;
using Xunit;

namespace NyangoPress.UnitTests.Notifications;

public class ContactPreferenceMappingTests
{
    private static readonly HashSet<NotificationChannel> Aucun = [];

    [Fact]
    public void Un_canal_decoche_est_refuse()
    {
        var p = CustomerContactPreferenceProvider.Map(allowWhatsApp: true, allowSms: false, allowEmail: true, unsubscribedAll: false, "WhatsApp", Aucun);
        Assert.Contains(NotificationChannel.Sms, p.RefusedChannels);
        Assert.DoesNotContain(NotificationChannel.Email, p.RefusedChannels);
        Assert.Equal(NotificationChannel.WhatsApp, p.PreferredChannel);
    }

    [Fact]
    public void Desabonne_de_tout_refuse_tous_les_canaux()
    {
        var p = CustomerContactPreferenceProvider.Map(true, true, true, unsubscribedAll: true, "Sms", Aucun);
        Assert.Equal(4, p.RefusedChannels.Count);
        Assert.Null(p.PreferredChannel);
    }

    [Fact]
    public void Un_canal_prefere_mais_refuse_n_est_pas_retenu()
    {
        var p = CustomerContactPreferenceProvider.Map(allowWhatsApp: false, true, false, false, "WhatsApp", Aucun);
        Assert.Null(p.PreferredChannel);
    }

    [Fact]
    public void Un_canal_desactive_par_configuration_est_saute()
    {
        var p = CustomerContactPreferenceProvider.Map(true, true, false, false, "WhatsApp", new HashSet<NotificationChannel> { NotificationChannel.WhatsApp });
        Assert.Contains(NotificationChannel.WhatsApp, p.RefusedChannels);
        Assert.Null(p.PreferredChannel); // le résolveur passera donc au SMS
    }
}
