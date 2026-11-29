using System.Net;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Notifications.Channels;
using Xunit;

namespace NyangoPress.UnitTests.Notifications;

public class SmsChannelTests
{
    private static string Reponse(int statusCode, string status) =>
        "{\"SMSMessageData\":{\"Message\":\"Sent to 1/1\",\"Recipients\":[{\"statusCode\":" + statusCode +
        ",\"number\":\"+237699123456\",\"status\":\"" + status + "\",\"cost\":\"XAF 0\",\"messageId\":\"ATXid_123\"}]}}";

    [Fact]
    public void Un_sms_accepte_renvoie_l_identifiant_du_fournisseur()
    {
        var r = SmsChannel.Interpret(HttpStatusCode.Created, Reponse(101, "Success"));
        Assert.True(r.Succeeded);
        Assert.Equal("ATXid_123", r.ProviderMessageId);
    }

    [Fact]
    public void Un_numero_invalide_est_un_echec_definitif()
    {
        var r = SmsChannel.Interpret(HttpStatusCode.Created, Reponse(403, "InvalidPhoneNumber"));
        Assert.False(r.Succeeded);
        Assert.True(r.IsPermanentFailure);
    }

    [Fact]
    public void Un_solde_insuffisant_est_temporaire()
    {
        var r = SmsChannel.Interpret(HttpStatusCode.Created, Reponse(405, "InsufficientBalance"));
        Assert.False(r.Succeeded);
        Assert.False(r.IsPermanentFailure);
    }

    [Fact]
    public void Une_cle_api_refusee_est_definitive()
        => Assert.True(SmsChannel.Interpret(HttpStatusCode.Unauthorized, "The supplied authentication is invalid").IsPermanentFailure);

    [Fact]
    public void Une_panne_serveur_est_temporaire()
    {
        var r = SmsChannel.Interpret(HttpStatusCode.BadGateway, "");
        Assert.False(r.Succeeded);
        Assert.False(r.IsPermanentFailure);
    }

    [Theory]
    [InlineData("Success", SmsDeliveryReports.Outcome.Delivered)]
    [InlineData("Failed", SmsDeliveryReports.Outcome.Failed)]
    [InlineData("AbsentSubscriber", SmsDeliveryReports.Outcome.Failed)]
    [InlineData("Buffered", SmsDeliveryReports.Outcome.InProgress)]
    [InlineData("Truc", SmsDeliveryReports.Outcome.Unknown)]
    public void Les_accuses_de_reception_sont_classes(string status, SmsDeliveryReports.Outcome attendu)
        => Assert.Equal(attendu, SmsDeliveryReports.Classify(status));
}
