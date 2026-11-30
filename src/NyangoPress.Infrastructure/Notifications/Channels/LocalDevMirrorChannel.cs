using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>
/// Relais local de développement pour WhatsApp et SMS lorsque les jetons Meta / Africa's Talking
/// ne sont pas renseignés : envoie une copie lisible dans Mailpit (localhost:1025 / UI :8025)
/// et consigne l'identifiant réel d'envoi dans l'Outbox PostgreSQL.
/// </summary>
public sealed class LocalDevMirrorChannel(
    NotificationChannel channel,
    IOptions<SmtpOptions> smtpOptions,
    ILogger<LocalDevMirrorChannel> logger) : INotificationChannelSender
{
    public NotificationChannel Channel => channel;

    public async Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        var smtp = smtpOptions.Value;
        if (string.IsNullOrWhiteSpace(smtp.Host))
        {
            return ChannelSendResult.Success($"local-{channel.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}");
        }

        var badgeColor = channel == NotificationChannel.WhatsApp ? "#16A34A" : "#0284C7";
        var channelLabel = channel == NotificationChannel.WhatsApp ? "WhatsApp Cloud (Local)" : "SMS Gateway (Local)";
        var mirrorAddress = channel == NotificationChannel.WhatsApp
            ? "whatsapp-sandbox@nyangopress.local"
            : "sms-sandbox@nyangopress.local";

        try
        {
            var mime = new MimeMessage();
            mime.From.Add(new MailboxAddress($"{smtp.FromName} [{channelLabel}]", smtp.FromAddress));
            mime.To.Add(new MailboxAddress($"{message.RecipientName} ({message.RecipientAddress})", mirrorAddress));
            mime.Subject = $"[{channel}] → {message.RecipientAddress} · {message.Subject ?? message.TemplateKey}";

            var encodedBody = WebUtility.HtmlEncode(message.Body).Replace("\r\n", "<br>").Replace("\n", "<br>");
            mime.Body = new BodyBuilder
            {
                TextBody = $"[{channelLabel}] Destinataire : {message.RecipientName} ({message.RecipientAddress})\nModèle : {message.TemplateKey}\n\n{message.Body}",
                HtmlBody = $"""
                    <!DOCTYPE html>
                    <html><body style="margin:0;background:#f4f6f8;font-family:Arial,Helvetica,sans-serif;">
                      <div style="max-width:560px;margin:24px auto;background:#ffffff;border-radius:10px;padding:24px;border-left:5px solid {badgeColor};">
                        <div style="display:inline-block;background:{badgeColor};color:#fff;padding:4px 10px;border-radius:12px;font-size:12px;font-weight:bold;margin-bottom:12px;">
                          {channelLabel}
                        </div>
                        <p style="margin:0 0 8px;color:#475569;font-size:13px;">
                          <strong>Destinataire :</strong> {WebUtility.HtmlEncode(message.RecipientName)} ({WebUtility.HtmlEncode(message.RecipientAddress)})<br>
                          <strong>Modèle :</strong> {WebUtility.HtmlEncode(message.TemplateKey)}
                        </p>
                        <hr style="border:none;border-top:1px solid #e2e8f0;margin:12px 0;">
                        <p style="font-size:15px;line-height:1.5;color:#0f172a;">{encodedBody}</p>
                      </div>
                    </body></html>
                    """
            }.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(smtp.Host, smtp.Port, ParseSecurity(smtp.Security), ct);
            if (!string.IsNullOrWhiteSpace(smtp.UserName))
                await client.AuthenticateAsync(smtp.UserName, smtp.Password ?? string.Empty, ct);

            var response = await client.SendAsync(mime, ct);
            await client.DisconnectAsync(true, ct);

            logger.LogInformation(
                "[{Channel} -> Mailpit] Message {MessageId} ({TemplateKey}) acheminé vers {Address}.",
                channel, message.Id, message.TemplateKey, message.RecipientAddress);

            return ChannelSendResult.Success($"mailpit-{channel.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}") with
            {
                IsDelivered = true,
                ProviderResponse = NotificationRules.Truncate(response, 2000)
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Relais Mailpit indisponible pour {Channel} ({MessageId}), fallback log local.", channel, message.Id);
            return ChannelSendResult.Success($"local-log-{channel.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}") with
            {
                ProviderResponse = NotificationRules.Truncate(ex.Message, 500)
            };
        }
    }

    private static SecureSocketOptions ParseSecurity(string value)
        => Enum.TryParse<SecureSocketOptions>(value, ignoreCase: true, out var parsed) ? parsed : SecureSocketOptions.Auto;
}
