using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using Xunit;

namespace NyangoPress.UnitTests.Notifications;

public class ChannelFallbackTests
{
    private static NotificationRecipient Client(string? email = "awa@test.cm", string? phone = "+237600000000")
        => NotificationRecipient.ForCustomer(Guid.NewGuid(), "Awa", email, phone);

    private static NotificationRequest Request(NotificationRecipient recipient, params NotificationChannel[] channels)
        => new()
        {
            TemplateKey = NotificationTemplateKeys.OrderReady,
            Recipient = recipient,
            Channels = channels.Length > 0 ? channels : null
        };

    private static ContactPreferences Refuses(params NotificationChannel[] channels)
        => new(new HashSet<NotificationChannel>(channels));

    [Fact]
    public void Client_avec_telephone_recoit_d_abord_sur_WhatsApp_avec_secours()
    {
        var result = NotificationChannelResolver.Resolve(Request(Client()), null);

        var single = Assert.Single(result);
        Assert.Equal(NotificationChannel.WhatsApp, single.Channel);
        Assert.True(single.AllowFallback);
    }

    [Fact]
    public void Client_qui_refuse_WhatsApp_recoit_par_SMS()
    {
        var result = NotificationChannelResolver.Resolve(Request(Client()), Refuses(NotificationChannel.WhatsApp));

        Assert.Equal(NotificationChannel.Sms, Assert.Single(result).Channel);
    }

    [Fact]
    public void Client_sans_telephone_recoit_par_email()
    {
        var result = NotificationChannelResolver.Resolve(Request(Client(phone: null)), null);

        Assert.Equal(NotificationChannel.Email, Assert.Single(result).Channel);
    }

    [Fact]
    public void Le_canal_prefere_du_client_passe_en_premier()
    {
        var prefs = new ContactPreferences(new HashSet<NotificationChannel>(), NotificationChannel.Email);

        var result = NotificationChannelResolver.Resolve(Request(Client()), prefs);

        Assert.Equal(NotificationChannel.Email, Assert.Single(result).Channel);
    }

    [Fact]
    public void Un_canal_refuse_n_est_jamais_utilise_meme_demande_explicitement()
    {
        var result = NotificationChannelResolver.Resolve(
            Request(Client(), NotificationChannel.Sms, NotificationChannel.Email),
            Refuses(NotificationChannel.Sms));

        var single = Assert.Single(result);
        Assert.Equal(NotificationChannel.Email, single.Channel);
        Assert.False(single.AllowFallback);
    }

    [Fact]
    public void Employe_recoit_in_app_et_email_sans_secours()
    {
        var employee = NotificationRecipient.ForUser(Guid.NewGuid(), "Cabrel", "cabrel@test.cm", null);

        var result = NotificationChannelResolver.Resolve(Request(employee), null);

        Assert.Equal(new[] { NotificationChannel.InApp, NotificationChannel.Email }, result.Select(r => r.Channel));
        Assert.All(result, r => Assert.False(r.AllowFallback));
    }

    [Fact]
    public void Le_secours_suit_l_ordre_WhatsApp_SMS_email()
    {
        var recipient = Client();

        var afterWhatsApp = NotificationChannelResolver.NextFallback(NotificationChannel.WhatsApp, recipient, null, [NotificationChannel.WhatsApp]);
        var afterSms = NotificationChannelResolver.NextFallback(NotificationChannel.Sms, recipient, null, [NotificationChannel.WhatsApp, NotificationChannel.Sms]);
        var afterEmail = NotificationChannelResolver.NextFallback(NotificationChannel.Email, recipient, null,
            [NotificationChannel.WhatsApp, NotificationChannel.Sms, NotificationChannel.Email]);

        Assert.Equal(NotificationChannel.Sms, afterWhatsApp);
        Assert.Equal(NotificationChannel.Email, afterSms);
        Assert.Null(afterEmail);
    }

    [Fact]
    public void Le_secours_saute_un_canal_refuse()
    {
        var next = NotificationChannelResolver.NextFallback(
            NotificationChannel.WhatsApp, Client(), Refuses(NotificationChannel.Sms), [NotificationChannel.WhatsApp]);

        Assert.Equal(NotificationChannel.Email, next);
    }
}
