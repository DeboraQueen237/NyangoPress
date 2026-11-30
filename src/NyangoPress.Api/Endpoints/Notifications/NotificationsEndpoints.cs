using Hangfire;
using Hangfire.Dashboard;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Domain.Customers;
using NyangoPress.Domain.Settings;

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

        group.MapPost("/campaigns", SendCampaignAsync)
            .WithSummary("Met une campagne promotionnelle en file pour les clients éligibles.");

        group.MapPut("/reminders", SaveRemindersAsync)
            .WithSummary("Enregistre les règles de rappels de retrait.");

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

    private static async Task<IResult> SendCampaignAsync(
        SendCampaignRequest body,
        AppDbContext db,
        INotificationService notifications,
        ICurrentUser currentUser,
        CancellationToken ct)
    {
        if (body.Channels.Count == 0)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["channels"] = ["Choisissez au moins un canal."]
            });

        var customers = await db.Set<Customer>()
            .AsNoTracking()
            .Include(c => c.ContactPreference)
            .Include(c => c.Orders)
            .Where(c => c.MergedIntoCustomerId == null
                && c.ContactPreference.MarketingConsent
                && !c.ContactPreference.UnsubscribedAll)
            .ToListAsync(ct);

        var eligible = body.Audience switch
        {
            "SILVER_PLUS" => customers.Where(c => c.LoyaltyPoints >= 500),
            "INACTIVE_30D" => customers.Where(c =>
                c.Orders.Count == 0 ||
                c.Orders.Max(o => o.CreatedAt) <= DateTimeOffset.UtcNow.AddDays(-30)),
            "ALL_OPTIN" => customers,
            _ => Enumerable.Empty<Customer>()
        };

        var channels = body.Channels
            .Distinct()
            .Select(c => Enum.TryParse<NotificationChannel>(c, true, out var channel) ? channel : (NotificationChannel?)null)
            .Where(c => c.HasValue)
            .Select(c => c!.Value)
            .ToList();
        if (channels.Count == 0)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["channels"] = ["Canaux non pris en charge."]
            });

        var scheduledFor = body.ScheduledFor;
        if (scheduledFor is not null && scheduledFor <= DateTimeOffset.UtcNow)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["scheduledFor"] = ["La date d'envoi est déjà passée."]
            });

        var eligibleList = eligible.ToList();
        var templateKey = $"{NotificationTemplateKeys.MarketingCampaign}:{body.CampaignId}";
        var customFr = body.Message
            .Replace("{nom}", "{{CustomerName}}")
            .Replace("{code}", "{{CampaignCode}}")
            .Replace("{reduction}", "{{Reduction}}")
            .Replace("{date_fin}", "{{EndDate}}")
            + "\n\nRépondez STOP pour ne plus recevoir nos offres.";
        var customEn = body.Message
            .Replace("{nom}", "{{CustomerName}}")
            .Replace("{code}", "{{CampaignCode}}")
            .Replace("{reduction}", "{{Reduction}}")
            .Replace("{date_fin}", "{{EndDate}}")
            + "\n\nReply STOP to unsubscribe from promotional messages.";

        db.Set<NotificationTemplate>().AddRange(
            new NotificationTemplate { Key = templateKey, Channel = NotificationChannel.Email, Language = "fr", Subject = $"Offre NyangoPress : {body.PromoCode}", Body = customFr, IsActive = true, BranchId = currentUser.BranchId },
            new NotificationTemplate { Key = templateKey, Channel = NotificationChannel.Email, Language = "en", Subject = $"NyangoPress offer: {body.PromoCode}", Body = customEn, IsActive = true, BranchId = currentUser.BranchId },
            new NotificationTemplate { Key = templateKey, Channel = NotificationChannel.Sms, Language = "fr", Body = customFr, IsActive = true, BranchId = currentUser.BranchId },
            new NotificationTemplate { Key = templateKey, Channel = NotificationChannel.Sms, Language = "en", Body = customEn, IsActive = true, BranchId = currentUser.BranchId });
        await db.SaveChangesAsync(ct);

        var queued = 0;
        foreach (var customer in eligibleList)
        {
            var language = customer.ContactPreference.PreferredLanguage.ToString().Equals("En", StringComparison.OrdinalIgnoreCase) ? "en" : "fr";
            var endDate = language == "fr" ? body.EndDateFr : body.EndDateEn;
            var reduction = $"{body.Reduction} {(language == "fr" ? "de réduction" : "off")}";
            var receipt = await notifications.SendAsync(new NotificationRequest
            {
                TemplateKey = templateKey,
                Recipient = NotificationRecipient.ForCustomer(
                    customer.Id,
                    customer.FullName,
                    customer.Email,
                    customer.WhatsAppNumber ?? customer.Phone,
                    language),
                Variables = new Dictionary<string, string>
                {
                    ["CustomerName"] = customer.FullName,
                    ["CampaignCode"] = body.PromoCode,
                    ["Reduction"] = reduction,
                    ["EndDate"] = endDate
                },
                Channels = channels,
                ScheduledFor = scheduledFor,
                Priority = NotificationPriority.Normal,
                CorrelationId = $"campaign:{body.CampaignId}:{customer.Id}"
            }, ct);

            if (receipt.Queued) queued++;
        }

        return Results.Accepted(value: new SendCampaignResponse(queued, eligibleList.Count));
    }

    private static async Task<IResult> SaveRemindersAsync(
        SaveRemindersRequest body,
        AppDbContext db,
        ICurrentUser currentUser,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Message))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["message"] = ["Le message du rappel ne peut pas être vide."]
            });

        var values = new Dictionary<string, string>
        {
            ["notifications.reminders.enabled"] = body.EnabledRules.Count.ToString(),
            ["notifications.reminders.rules"] = System.Text.Json.JsonSerializer.Serialize(body.EnabledRules),
            ["notifications.reminders.time"] = body.Time,
            ["notifications.reminders.message"] = body.Message
        };

        foreach (var (key, value) in values)
        {
            var setting = await db.Set<Setting>()
                .FirstOrDefaultAsync(s => s.BranchId == currentUser.BranchId && s.Key == key, ct);
            if (setting is null)
                db.Set<Setting>().Add(new Setting { Key = key, Value = value, BranchId = currentUser.BranchId });
            else
                setting.Value = value;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { Saved = true, ActiveRules = body.EnabledRules.Count });
    }
}

/// <param name="Channel">"InApp", "Email", "WhatsApp" ou "Sms". Vide = choix automatique.</param>
public sealed record SendTestNotificationRequest(string? Name, string? Email, string? Phone, string? Language, NotificationChannel? Channel);

public sealed record SendCampaignRequest(
    Guid CampaignId,
    string PromoCode,
    string Audience,
    IReadOnlyList<string> Channels,
    string Message,
    string Reduction,
    string EndDateFr,
    string EndDateEn,
    DateTimeOffset? ScheduledFor);

public sealed record SendCampaignResponse(int Queued, int Eligible);

public sealed record SaveRemindersRequest(IReadOnlyList<string> EnabledRules, string Time, string Message);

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
