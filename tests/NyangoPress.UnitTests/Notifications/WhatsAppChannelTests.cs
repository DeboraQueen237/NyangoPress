using System.Net;
using NyangoPress.Infrastructure.Notifications.Channels;
using Xunit;

namespace NyangoPress.UnitTests.Notifications;

public sealed class WhatsAppChannelTests
{
    [Fact]
    public void Interpret_Success_ReturnsSucceededResultWithProviderId()
    {
        var json = """
        {
          "messaging_product": "whatsapp",
          "contacts": [{ "input": "237670000000", "wa_id": "237670000000" }],
          "messages": [{ "id": "wamid.HBgLMjM3Njcw..." }]
        }
        """;

        var result = WhatsAppChannel.Interpret(HttpStatusCode.OK, json);

        Assert.True(result.Succeeded);
        Assert.Equal("wamid.HBgLMjM3Njcw...", result.ProviderMessageId);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Interpret_RateLimitError_ReturnsTransient()
    {
        var json = """
        {
          "error": {
            "message": "(#130429) Rate limit hit",
            "type": "OAuthException",
            "code": 130429,
            "fbtrace_id": "A1B2C3D4"
          }
        }
        """;

        var result = WhatsAppChannel.Interpret(HttpStatusCode.TooManyRequests, json);

        Assert.False(result.Succeeded);
        Assert.False(result.IsPermanentFailure);
        Assert.Contains("rate-limit", result.Error);
    }

    [Fact]
    public void Interpret_InvalidPhoneNumberError_ReturnsPermanent()
    {
        var json = """
        {
          "error": {
            "message": "(#131026) Message undeliverable",
            "type": "OAuthException",
            "code": 131026,
            "fbtrace_id": "A1B2C3D4"
          }
        }
        """;

        var result = WhatsAppChannel.Interpret(HttpStatusCode.BadRequest, json);

        Assert.False(result.Succeeded);
        Assert.True(result.IsPermanentFailure);
        Assert.Contains("131026", result.Error);
    }
}
