using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Canal SMS via Africa's Talking (API « messaging » classique, formulaire HTTP).
/// En sandbox, les SMS apparaissent dans le simulateur du tableau de bord Africa's Talking.
/// Le texte n'est jamais journalisé (il peut contenir un code ou un mot de passe temporaire).
/// </summary>
public sealed class SmsChannel(IOptions<SmsOptions> options, ILogger<SmsChannel> logger) : INotificationChannelSender
{
    // Un seul HttpClient pour toute l'application (recommandation Microsoft), connexions renouvelées toutes les 5 min.
    private static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    public NotificationChannel Channel => NotificationChannel.Sms;

    public async Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            return ChannelSendResult.Permanent("SMS non configuré (Sms:Username / Sms:ApiKey manquants).");

        var form = new List<KeyValuePair<string, string>>
        {
            new("username", o.Username),
            new("to", message.RecipientAddress),
            new("message", message.Body)
        };
        if (!string.IsNullOrWhiteSpace(o.SenderId))
            form.Add(new("from", o.SenderId));

        using var request = new HttpRequestMessage(HttpMethod.Post, o.Endpoint) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Add("apiKey", o.ApiKey!);
        request.Headers.Add("Accept", "application/json");

        string body;
        HttpStatusCode status;
        try
        {
            using var response = await Http.SendAsync(request, ct);
            status = response.StatusCode;
            body = await response.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Africa's Talking injoignable pour le message {MessageId}.", message.Id);
            return ChannelSendResult.Transient($"Africa's Talking injoignable : {ex.Message}");
        }

        var result = Interpret(status, body);
        if (!result.Succeeded)
            logger.LogWarning("SMS {MessageId} refusé par Africa's Talking : {Error}", message.Id, result.Error);
        return result;
    }

    /// <summary>
    /// Traduit la réponse d'Africa's Talking. Codes destinataire : 100/101/102 = accepté ;
    /// 402, 403, 404, 406, 407, 409 = refus définitif (numéro invalide, liste noire...) ; le reste = temporaire.
    /// </summary>
    public static ChannelSendResult Interpret(HttpStatusCode status, string body)
    {
        var raw = NotificationRules.Truncate(body, 2000);

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return ChannelSendResult.Permanent("Clé API Africa's Talking refusée (vérifiez Sms:Username et Sms:ApiKey).") with { ProviderResponse = raw };
        if ((int)status >= 500)
            return ChannelSendResult.Transient($"Erreur serveur Africa's Talking ({(int)status}).") with { ProviderResponse = raw };
        if ((int)status >= 400)
            return ChannelSendResult.Permanent($"Requête refusée par Africa's Talking ({(int)status}) : {raw}") with { ProviderResponse = raw };

        JsonElement recipient;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var recipients = doc.RootElement.GetProperty("SMSMessageData").GetProperty("Recipients");
            if (recipients.GetArrayLength() == 0)
            {
                var info = doc.RootElement.GetProperty("SMSMessageData").TryGetProperty("Message", out var m) ? m.GetString() : null;
                return ChannelSendResult.Permanent($"Aucun destinataire accepté : {info}") with { ProviderResponse = raw };
            }
            recipient = recipients[0].Clone();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return ChannelSendResult.Transient("Réponse Africa's Talking illisible.") with { ProviderResponse = raw };
        }

        var code = recipient.TryGetProperty("statusCode", out var c) && c.TryGetInt32(out var parsed) ? parsed : 0;
        var label = recipient.TryGetProperty("status", out var s) ? s.GetString() : null;
        var id = recipient.TryGetProperty("messageId", out var i) ? i.GetString() : null;

        return code switch
        {
            100 or 101 or 102 => ChannelSendResult.Success(id) with { ProviderResponse = raw },
            402 or 403 or 404 or 406 or 407 or 409 => ChannelSendResult.Permanent($"SMS refusé ({code} {label}).") with { ProviderResponse = raw },
            _ => ChannelSendResult.Transient($"SMS non envoyé ({code} {label}).") with { ProviderResponse = raw }
        };
    }
}
