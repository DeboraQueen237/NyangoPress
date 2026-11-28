using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using NyangoPress.Infrastructure.Notifications;

namespace NyangoPress.Api.Endpoints.Notifications;

/// <summary>
/// Webhook public appelé par Africa's Talking pour les accusés de réception SMS.
/// Exception assumée à la règle « tout endpoint est protégé » : Africa's Talking ne peut pas se connecter.
/// Protection : jeton secret dans l'URL (Sms:WebhookToken), comparaison à temps constant, limite de débit « public ».
/// URL à déclarer chez Africa's Talking : https://VOTRE-DOMAINE/api/webhooks/sms/africastalking?token=VOTRE_JETON
/// </summary>
public static class SmsWebhookEndpoints
{
    public static WebApplication MapSmsWebhook(this WebApplication app)
    {
        app.MapPost("/api/webhooks/sms/africastalking", HandleAsync)
            .WithTags("Notifications")
            .WithSummary("Accusés de réception SMS (Africa's Talking). Appelé par le fournisseur, pas par l'UI.")
            .AllowAnonymous()
            .RequireRateLimiting("public")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> HandleAsync(HttpRequest request, string? token, IOptions<SmsOptions> options,
        SmsDeliveryReports reports, CancellationToken ct)
    {
        var expected = options.Value.WebhookToken;
        if (string.IsNullOrWhiteSpace(expected) || !SameSecret(token, expected))
            return Results.Unauthorized();

        if (!request.HasFormContentType)
            return Results.BadRequest();

        // Lecture manuelle du formulaire (pas de [FromForm] : évite l'exigence anti-forgery sur un appel serveur à serveur).
        var form = await request.ReadFormAsync(ct);
        var id = form["id"].ToString();
        if (string.IsNullOrWhiteSpace(id))
            return Results.BadRequest();

        await reports.ApplyAsync(id, form["status"].ToString(), form["failureReason"].ToString(), ct);

        // Toujours 200 si le jeton est bon : sinon Africa's Talking renvoie l'accusé en boucle.
        return Results.Ok();
    }

    private static bool SameSecret(string? provided, string expected)
        => provided is not null
           && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));
}
