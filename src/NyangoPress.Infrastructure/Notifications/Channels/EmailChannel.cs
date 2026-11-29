using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Channels;

/// <summary>Canal e-mail via MailKit. En développement, tout arrive dans Mailpit (http://localhost:8025).</summary>
public sealed class EmailChannel(IOptions<SmtpOptions> options, ILogger<EmailChannel> logger) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.Email;

    public async Task<ChannelSendResult> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        var o = options.Value;

        MimeMessage mime;
        try
        {
            mime = new MimeMessage();
            mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
            mime.To.Add(new MailboxAddress(message.RecipientName, message.RecipientAddress));
            mime.Subject = message.Subject ?? "NyangoPress";
            mime.Body = new BodyBuilder
            {
                TextBody = message.Body,
                HtmlBody = ToHtml(message.Body)
            }.ToMessageBody();
        }
        catch (Exception ex) when (ex is ParseException or ArgumentException)
        {
            return ChannelSendResult.Permanent($"Adresse e-mail invalide : {ex.Message}");
        }

        if (!string.IsNullOrEmpty(message.AttachmentKeys))
            logger.LogWarning("Pièces jointes pas encore gérées (prévu en J3) pour le message {MessageId}.", message.Id);

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(o.Host, o.Port, ParseSecurity(o.Security), ct);
            if (!string.IsNullOrWhiteSpace(o.UserName))
                await client.AuthenticateAsync(o.UserName, o.Password ?? string.Empty, ct);

            var response = await client.SendAsync(mime, ct);
            await client.DisconnectAsync(true, ct);

            return ChannelSendResult.Success(mime.MessageId) with
            {
                ProviderResponse = NotificationRules.Truncate(response, 2000)
            };
        }
        catch (SmtpCommandException ex) when ((int)ex.StatusCode >= 500)
        {
            // 5xx = refus définitif du serveur (boîte inexistante, adresse rejetée...) : inutile de réessayer.
            return ChannelSendResult.Permanent($"Refus SMTP {(int)ex.StatusCode} : {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Échec d'envoi de l'e-mail {MessageId} via {Host}:{Port}.", message.Id, o.Host, o.Port);
            return ChannelSendResult.Transient(ex.Message);
        }
    }

    private static SecureSocketOptions ParseSecurity(string value)
        => Enum.TryParse<SecureSocketOptions>(value, ignoreCase: true, out var parsed) ? parsed : SecureSocketOptions.Auto;

    /// <summary>Mise en page simple. Le texte est encodé : une variable ne peut pas injecter de HTML.</summary>
    private static string ToHtml(string body)
    {
        var encoded = WebUtility.HtmlEncode(body).Replace("\r\n", "<br>").Replace("\n", "<br>");
        return $"""
            <!DOCTYPE html>
            <html><body style="margin:0;background:#f4f6f8;font-family:Arial,Helvetica,sans-serif;">
              <div style="max-width:560px;margin:24px auto;background:#ffffff;border-radius:8px;padding:24px;">
                <h2 style="margin:0 0 16px;color:#0b5cad;">NyangoPress</h2>
                <p style="font-size:15px;line-height:1.5;color:#222;">{encoded}</p>
                <hr style="border:none;border-top:1px solid #e3e6ea;margin:24px 0 12px;">
                <p style="font-size:12px;color:#888;">Message automatique, merci de ne pas répondre. / Automated message, please do not reply.</p>
              </div>
            </body></html>
            """;
    }
}
