using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Canal WhatsApp via l'API officielle WhatsApp Business Cloud de Meta (Graph API).
/// Envoie des messages texte ou des notifications d'entreprise.
/// </summary>
public sealed class WhatsAppChannel(IOptions<WhatsAppOptions> options, ILogger<WhatsAppChannel> logger) : INotificationChannelSender
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromSeconds(25)
    };

    public NotificationChannel Channel => NotificationChannel.WhatsApp;

    public async Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            return ChannelSendResult.Permanent("WhatsApp Cloud API non configuré (PhoneNumberId / AccessToken manquants).");

        // Format international E.164 sans le '+' requis par WhatsApp Cloud API (ex: 2376XXXXXXXX)
        var recipient = (message.RecipientAddress ?? "").TrimStart('+').Replace(" ", "").Replace("-", "");
        if (string.IsNullOrWhiteSpace(recipient))
            return ChannelSendResult.Permanent("Numéro de téléphone destinataire invalide pour WhatsApp.");

        // Construction du payload Meta Cloud API (type standard 'text')
        var payload = new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = recipient,
            type = "text",
            text = new
            {
                preview_url = false,
                body = message.Body
            }
        };

        var json = JsonSerializer.Serialize(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, o.Endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.AccessToken);

        string responseBody;
        HttpStatusCode statusCode;

        try
        {
            using var response = await Http.SendAsync(request, ct);
            statusCode = response.StatusCode;
            responseBody = await response.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "API WhatsApp Cloud injoignable pour le message {MessageId}.", message.Id);
            return ChannelSendResult.Transient($"Meta Graph API injoignable : {ex.Message}");
        }

        var result = Interpret(statusCode, responseBody);
        if (!result.Succeeded)
            logger.LogWarning("WhatsApp {MessageId} rejeté par Meta : {Error}", message.Id, result.Error);

        return result;
    }

    public static ChannelSendResult Interpret(HttpStatusCode status, string body)
    {
        var raw = NotificationRules.Truncate(body, 2000);

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return ChannelSendResult.Permanent("Jeton Meta WhatsApp révoqué ou droits insuffisants.") with { ProviderResponse = raw };

        if ((int)status >= 500)
            return ChannelSendResult.Transient($"Erreur serveur Meta ({(int)status}).") with { ProviderResponse = raw };

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (root.TryGetProperty("error", out var errorProp))
            {
                var message = errorProp.TryGetProperty("message", out var m) ? m.GetString() : "Erreur Meta";
                var code = errorProp.TryGetProperty("code", out var c) ? c.GetInt32() : 0;

                // Erreurs temporaires (quota de requêtes, rate-limit 130429, retryable)
                if (code is 80007 or 130429 or 131016)
                    return ChannelSendResult.Transient($"Meta rate-limit ({code}) : {message}") with { ProviderResponse = raw };

                return ChannelSendResult.Permanent($"Refus WhatsApp ({code}) : {message}") with { ProviderResponse = raw };
            }

            if (root.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0)
            {
                var msgId = messages[0].GetProperty("id").GetString();
                return ChannelSendResult.Success(msgId) with { ProviderResponse = raw };
            }
        }
        catch (JsonException)
        {
            // Erreur de formatage non-JSON
        }

        if (status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Accepted)
            return ChannelSendResult.Success() with { ProviderResponse = raw };

        return ChannelSendResult.Permanent($"Réponse inattendue WhatsApp ({(int)status}) : {raw}") with { ProviderResponse = raw };
    }
}
