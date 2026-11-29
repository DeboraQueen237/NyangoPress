using Hangfire;
using Hangfire.Dashboard;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Api.Endpoints.Notifications;

/// <summary>
/// Endpoints du module Notifications + tableau de bord Hangfire.
/// Branché automatiquement par NotificationsApiModule (découvert par ModuleCatalog).
/// </summary>
public static class NotificationsEndpoints
{
    public static WebApplication MapNotificationsModule(this WebApplication app)
    {
        // Politique nommée de Dev 1 (Policies.cs) : Admin ou Manager, connecté, mot de passe temporaire déjà changé.
        var group = app.MapGroup("/api/notifications")
            .WithTags("Notifications")
            .RequireAuthorization(Policies.ManageNotifications);

        group.MapPost("/test", SendTestAsync)
            .WithSummary("Envoie un message de test (modèle system.test) sur un canal.");

        group.MapGet("/messages", GetMessagesAsync)
            .WithSummary("Derniers messages de la table d'envoi (journal simplifié).");

        group.MapPost("/messages/{id:guid}/resend", ResendAsync)
            .WithSummary("Relance manuelle d'un message en échec : il repart dans la file (nouvelles tentatives comprises).");

        if (!app.Configuration.GetValue("Notifications:UseFake", defaultValue: true))
        {
            app.MapSmsWebhook();

            // Déclaré comme une route (et non un middleware) : sinon la politique d'autorisation
            // par défaut de l'Api renvoie 401 avant d'arriver à Hangfire.
            // AllowAnonymous laisse passer la requête ; c'est le filtre Hangfire ci-dessous qui contrôle l'accès.
            app.MapHangfireDashboard("/hangfire", new DashboardOptions
            {
                DashboardTitle = "NyangoPress — tâches planifiées",
                // En développement : accessible uniquement depuis ton PC. Ailleurs : Admin ou Manager connecté.
                Authorization = app.Environment.IsDevelopment()
                    ? new IDashboardAuthorizationFilter[] { new LocalRequestsOnlyAuthorizationFilter() }
                    : new IDashboardAuthorizationFilter[] { new RoleDashboardAuthorizationFilter(Policies.RolesByPolicy[Policies.ManageNotifications]) }
            }).AllowAnonymous();
        }

        return app;
    }

    private static async Task<IResult> SendTestAsync(SendTestNotificationRequest body, INotificationService notifications, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Email) && string.IsNullOrWhiteSpace(body.Phone))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = ["Indiquez un e-mail ou un numéro de téléphone."]
            });

        var name = string.IsNullOrWhiteSpace(body.Name) ? "Test" : body.Name.Trim();
        var receipt = await notifications.SendAsync(new NotificationRequest
        {
            TemplateKey = NotificationTemplateKeys.SystemTest,
            Recipient = new NotificationRecipient
            {
                Name = name,
                Email = body.Email,
                Phone = body.Phone,
                Language = body.Language ?? "fr"
            },
            Variables = new Dictionary<string, string>
            {
                ["Name"] = name,
                ["SentAt"] = DateTimeOffset.Now.ToString("dd/MM/yyyy HH:mm")
            },
            Channels = body.Channel is { } channel ? new[] { channel } : null
        }, ct);

        return receipt.Queued
            ? Results.Accepted(value: receipt)
            : Results.Problem("Aucun canal utilisable pour ce destinataire.", statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    private static async Task<IResult> ResendAsync(Guid id, AppDbContext db, CancellationToken ct)
    {
        var message = await db.Set<NotificationMessage>().IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (message is null) return Results.NotFound();
        if (message.Status != NotificationStatus.Failed)
            return Results.Problem("Seul un message en échec peut être relancé.", statusCode: StatusCodes.Status409Conflict);

        message.Status = NotificationStatus.Pending;
        message.AttemptCount = 0;
        message.NextAttemptAt = DateTimeOffset.UtcNow;
        message.LastError = null;
        await db.SaveChangesAsync(ct);

        // L'OutboxProcessor (chaque minute) le reprend : historique des tentatives conservé.
        return Results.Accepted(value: new { message.Id, message.Status });
    }

    private static async Task<IResult> GetMessagesAsync(AppDbContext db, NotificationStatus? status, int? take, CancellationToken ct)
    {
        var query = db.Set<NotificationMessage>().IgnoreQueryFilters().AsNoTracking();
        if (status is not null)
            query = query.Where(m => m.Status == status);

        // Le texte du message n'est volontairement pas renvoyé : il peut contenir un mot de passe temporaire.
        var items = await query
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Clamp(take ?? 50, 1, 200))
            .Select(m => new
            {
                m.Id,
                m.TemplateKey,
                m.Channel,
                m.RecipientName,
                m.RecipientAddress,
                m.Status,
                m.AttemptCount,
                m.LastError,
                m.CreatedAt,
                m.SentAt,
                m.NextAttemptAt
            })
            .ToListAsync(ct);

        return Results.Ok(items);
    }
}

/// <param name="Channel">"InApp", "Email", "WhatsApp" ou "Sms". Vide = choix automatique.</param>
public sealed record SendTestNotificationRequest(string? Name, string? Email, string? Phone, string? Language, NotificationChannel? Channel);

/// <summary>Accès au tableau de bord Hangfire réservé aux rôles indiqués (hors développement).</summary>
public sealed class RoleDashboardAuthorizationFilter(IEnumerable<string> roles) : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var user = context.GetHttpContext().User;
        return user.Identity?.IsAuthenticated == true
            && !user.HasClaim("must_change_pwd", "true") // même règle que les politiques de Dev 1
            && roles.Any(user.IsInRole);
    }
}
