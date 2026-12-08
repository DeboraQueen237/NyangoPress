using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Catalog;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Customers;
using NyangoPress.Domain.Notifications;
using NyangoPress.Domain.Orders;
using NyangoPress.Domain.Settings;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Notifications;

namespace NyangoPress.Api.Endpoints.Notifications;

public static class CampaignsEndpoints
{
    private const string ReminderConfigKey = "notifications.reminders.config";
    private const string CampaignHistoryKey = "notifications.campaigns.history";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static WebApplication MapCampaignsModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/campaigns")
            .WithTags("Campagnes & Rappels")
            .RequireAuthorization(Policies.ManageNotifications);

        group.MapGet("/summary", GetSummaryAsync);
        group.MapPut("/reminders", SaveRemindersAsync);
        group.MapPost("/reminders/run", RunRemindersNowAsync);
        group.MapPost("/send", SendCampaignAsync);

        return app;
    }

    private static async Task<IResult> GetSummaryAsync(AppDbContext db, IConfiguration config, CancellationToken ct)
    {
        var rawPromos = await db.Set<Promotion>().AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.Code)
            .Select(p => new { p.Code, p.Name, p.DiscountPercent, p.DiscountAmount, p.EndsAt })
            .ToListAsync(ct);

        var dbPromos = rawPromos.Count > 0
            ? rawPromos.Select(p => new CampaignPromoOptionDto(
                p.Code,
                p.Name,
                p.DiscountPercent.HasValue ? $"-{p.DiscountPercent.Value:0} %" : $"-{p.DiscountAmount ?? 0:N0} FCFA",
                p.EndsAt)).ToList()
            :
            [
                new("NYANGO10", "Bienvenue NyangoPress", "-10 %", DateTime.UtcNow.AddMonths(3)),
                new("BIENVENUE15", "Offre Fidélité", "-15 %", DateTime.UtcNow.AddMonths(3)),
                new("VIP20", "Avantage VIP", "-20 %", DateTime.UtcNow.AddMonths(6))
            ];

        var customers = await db.Set<Customer>().AsNoTracking()
            .Where(c => !c.ContactPreference.UnsubscribedAll)
            .Select(c => new { c.Id, c.CustomerType })
            .ToListAsync(ct);

        var (recentCustomerIds, loyalCustomerIds) = await LoadAudienceSetsAsync(db, ct);

        var audiences = new List<CampaignAudienceDto>
        {
            new("ALL_OPTIN", "Tous les clients ayant accepté les notifications", "All opted-in customers", customers.Count),
            new("LOYAL_SILVER_PLUS", "Clients fidèles & B2B (2+ commandes ou Entreprise)", "Loyal & B2B customers (2+ orders or Corporate)",
                customers.Count(c => c.CustomerType == CustomerType.Corporate || loyalCustomerIds.Contains(c.Id))),
            new("INACTIVE_30D", "Clients inactifs depuis plus de 30 jours", "Customers inactive for >30 days",
                customers.Count(c => !recentCustomerIds.Contains(c.Id)))
        };

        var isEngineActive = !config.GetValue("Notifications:UseFake", defaultValue: true);
        var reminders = await LoadReminderConfigAsync(db, isEngineActive, ct);
        var history = await LoadHistoryAsync(db, ct);

        var pendingCount = await db.Set<NotificationMessage>().IgnoreQueryFilters().CountAsync(m => m.Status == NotificationStatus.Pending, ct);
        var sentCount = await db.Set<NotificationMessage>().IgnoreQueryFilters().CountAsync(m => m.Status == NotificationStatus.Sent || m.Status == NotificationStatus.Delivered, ct);
        var failedCount = await db.Set<NotificationMessage>().IgnoreQueryFilters().CountAsync(m => m.Status == NotificationStatus.Failed, ct);

        return Results.Ok(new CampaignSummaryDto(dbPromos, audiences, reminders, history, pendingCount, sentCount, failedCount));
    }

    private static async Task<IResult> SaveRemindersAsync(
        SaveReminderConfigRequest req,
        AppDbContext db,
        IConfiguration config,
        IServiceProvider sp,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.TemplateText))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["templateText"] = ["Le message du rappel est obligatoire."] });

        var isEngineActive = !config.GetValue("Notifications:UseFake", defaultValue: true);
        var rules = DefaultRules();
        var enabledMap = req.Rules.ToDictionary(r => r.Key, r => r.Enabled, StringComparer.OrdinalIgnoreCase);
        foreach (var r in rules)
        {
            if (enabledMap.TryGetValue(r.Key, out var enabled))
                r.Enabled = enabled;
        }

        var templateText = req.TemplateText.Trim();
        if (templateText.Length > 500)
            templateText = templateText[..500];

        var stored = new StoredReminderConfig(enabledMap, req.SendTime, templateText);
        await SaveSettingJsonAsync(db, ReminderConfigKey, stored, ct);

        // Synchroniser dynamiquement l'horaire Hangfire des rappels quotidiens
        var recurringJobs = sp.GetService<Hangfire.IRecurringJobManager>();
        var clock = sp.GetService<JobClock>();
        if (recurringJobs is not null && clock is not null && TimeOnly.TryParse(req.SendTime, out var sendAt))
        {
            var cron = $"{sendAt.Minute} {sendAt.Hour} * * *";
            var opts = new Hangfire.RecurringJobOptions { TimeZone = clock.Zone };
            Hangfire.RecurringJobManagerExtensions.AddOrUpdate<PickupReminderJob>(
                recurringJobs, "orders-pickup-reminders", j => j.SendPickupRemindersAsync(CancellationToken.None), cron, opts);
        }

        return Results.Ok(new ReminderConfigDto(rules, req.SendTime, templateText, isEngineActive));
    }

    private static async Task<IResult> RunRemindersNowAsync(
        AppDbContext db,
        PickupReminderJob pickupJob,
        AbandonedOrdersJob abandonedJob,
        IServiceProvider sp,
        CancellationToken ct)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var pendingBefore = await db.Set<NotificationMessage>().IgnoreQueryFilters().CountAsync(m => m.Status == NotificationStatus.Pending, ct);

        await pickupJob.SendReadyNoticesAsync(ct);
        await pickupJob.SendPickupRemindersAsync(ct);
        await abandonedJob.RunAsync(ct);

        var lowStock = sp.GetService<LowStockJob>();
        if (lowStock is not null) await lowStock.RunAsync(ct);

        var maint = sp.GetService<EquipmentMaintenanceJob>();
        if (maint is not null) await maint.RunAsync(ct);

        var outbox = sp.GetService<OutboxProcessor>();
        if (outbox is not null)
        {
            await outbox.ProcessPendingAsync(ct);
        }

        var recentKeys = (await db.Set<NotificationMessage>().IgnoreQueryFilters()
            .Select(m => new { m.TemplateKey, m.CreatedAt })
            .ToListAsync(ct))
            .Where(m => m.CreatedAt >= startedAt)
            .Select(m => m.TemplateKey)
            .ToList();

        var readyCount = recentKeys.Count(k => k == NotificationTemplateKeys.OrderReady);
        var reminderCount = recentKeys.Count(k => k == NotificationTemplateKeys.PickupReminder);
        var abandonedCount = recentKeys.Count(k => k is NotificationTemplateKeys.OrderAbandoned or NotificationTemplateKeys.OrderAbandonedFinal);

        var pendingAfter = await db.Set<NotificationMessage>().IgnoreQueryFilters().CountAsync(m => m.Status == NotificationStatus.Pending, ct);
        return Results.Ok(new OutboxRunResultDto(readyCount, reminderCount, abandonedCount, pendingBefore, pendingAfter));
    }

    private static async Task<IResult> SendCampaignAsync(
        SendCampaignRequest req,
        AppDbContext db,
        INotificationService notifications,
        IServiceProvider sp,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.MessageTemplate))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["messageTemplate"] = ["Le message est obligatoire."] });

        var requestedChannels = new List<NotificationChannel>();
        if (req.SendWhatsApp) requestedChannels.Add(NotificationChannel.WhatsApp);
        if (req.SendSms) requestedChannels.Add(NotificationChannel.Sms);
        if (req.SendEmail) requestedChannels.Add(NotificationChannel.Email);

        if (requestedChannels.Count == 0)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["channels"] = ["Sélectionnez au moins un canal."] });

        var promo = await db.Set<Promotion>().AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == req.PromoCode, ct);

        var promoLabel = promo?.Name ?? req.PromoCode;
        var discountLabel = promo is not null
            ? (promo.DiscountPercent.HasValue ? $"{promo.DiscountPercent.Value:0} %" : $"{promo.DiscountAmount ?? 0:N0} FCFA")
            : "10 %";
        var endDateLabel = promo?.EndsAt?.ToString("dd/MM/yyyy") ?? DateTime.UtcNow.AddDays(30).ToString("dd/MM/yyyy");

        var (recentCustomerIds, loyalCustomerIds) = await LoadAudienceSetsAsync(db, ct);

        var allCustomers = await db.Set<Customer>().AsNoTracking()
            .Where(c => !c.ContactPreference.UnsubscribedAll)
            .ToListAsync(ct);

        var targets = req.AudienceCode switch
        {
            "LOYAL_SILVER_PLUS" => allCustomers.Where(c => c.CustomerType == CustomerType.Corporate || loyalCustomerIds.Contains(c.Id)).ToList(),
            "INACTIVE_30D" => allCustomers.Where(c => !recentCustomerIds.Contains(c.Id)).ToList(),
            _ => allCustomers
        };

        var batchId = Guid.NewGuid();
        var queued = 0;

        foreach (var c in targets)
        {
            var body = req.MessageTemplate
                .Replace("{nom}", c.FullName, StringComparison.OrdinalIgnoreCase)
                .Replace("{code}", req.PromoCode, StringComparison.OrdinalIgnoreCase)
                .Replace("{reduction}", discountLabel, StringComparison.OrdinalIgnoreCase)
                .Replace("{date_fin}", endDateLabel, StringComparison.OrdinalIgnoreCase);

            var receipt = await notifications.SendAsync(new NotificationRequest
            {
                TemplateKey = NotificationTemplateKeys.PromoCampaign,
                Recipient = NotificationRecipient.ForCustomer(
                    c.Id,
                    c.FullName,
                    c.Email,
                    c.WhatsAppNumber ?? c.Phone,
                    c.ContactPreference.PreferredLanguage == PreferredLanguage.En ? "en" : "fr"),
                Variables = new Dictionary<string, string>
                {
                    ["CustomerName"] = c.FullName,
                    ["PromoCode"] = req.PromoCode,
                    ["Discount"] = discountLabel,
                    ["EndDate"] = endDateLabel,
                    ["CustomMessage"] = body
                },
                Channels = requestedChannels,
                ScheduledFor = req.ScheduledFor,
                CorrelationId = $"campaign-{batchId:N}-{c.Id:N}"
            }, ct);

            queued += receipt.MessageIds.Count;
        }

        var processedImmediately = 0;
        if (req.ScheduledFor is null || req.ScheduledFor <= DateTimeOffset.UtcNow)
        {
            var outbox = sp.GetService<OutboxProcessor>();
            if (outbox is not null)
            {
                await outbox.ProcessPendingAsync(ct);
                processedImmediately = queued;
            }
        }

        var channelSummary = string.Join(", ", requestedChannels.Select(c => c switch
        {
            NotificationChannel.WhatsApp => "WhatsApp",
            NotificationChannel.Sms => "SMS",
            NotificationChannel.Email => "E-mail",
            _ => c.ToString()
        }));

        var batch = new CampaignBatchDto(
            batchId,
            req.PromoCode,
            promoLabel,
            req.AudienceCode,
            channelSummary,
            targets.Count,
            queued,
            req.ScheduledFor is { } s && s > DateTimeOffset.UtcNow ? "Planifiée / Scheduled" : "Envoyée / Dispatched",
            req.ScheduledFor ?? DateTimeOffset.UtcNow);

        var history = await LoadHistoryAsync(db, ct);
        history.Insert(0, batch);
        if (history.Count > 25) history = history.Take(25).ToList();
        await SaveSettingJsonAsync(db, CampaignHistoryKey, history, ct);

        return Results.Ok(new SendCampaignResultDto(batch, targets.Count, queued, processedImmediately));
    }

    private sealed record StoredReminderConfig(Dictionary<string, bool> Enabled, string SendTime, string TemplateText);

    private static List<ReminderRuleItemDto> DefaultRules() =>
    [
        new("READY", "Dès que les vêtements sont prêts", "As soon as garments are ready", true),
        new("BEFORE_2D", "2 jours avant la date de retrait", "2 days before pickup date", true),
        new("BEFORE_1D", "La veille", "The day before pickup", true),
        new("SAME_DAY", "Le jour même", "On pickup day", true),
        new("AFTER_1D", "Le lendemain de la date prévue", "1 day after due date", true),
        new("AFTER_7D", "7 jours après la date prévue", "7 days after due date", false)
    ];

    private static async Task<(HashSet<Guid> RecentCustomerIds, HashSet<Guid> LoyalCustomerIds)> LoadAudienceSetsAsync(AppDbContext db, CancellationToken ct)
    {
        var cutoff30d = DateTimeOffset.UtcNow.AddDays(-30);
        var orders = await db.Set<Order>().AsNoTracking()
            .Select(o => new { o.CustomerId, o.CreatedAt })
            .ToListAsync(ct);

        var recentCustomerIds = orders
            .Where(o => o.CreatedAt >= cutoff30d)
            .Select(o => o.CustomerId)
            .ToHashSet();

        var loyalCustomerIds = orders
            .GroupBy(o => o.CustomerId)
            .Where(g => g.Count() >= 2)
            .Select(g => g.Key)
            .ToHashSet();

        return (recentCustomerIds, loyalCustomerIds);
    }

    private static async Task<ReminderConfigDto> LoadReminderConfigAsync(AppDbContext db, bool isEngineActive, CancellationToken ct)
    {
        var rules = DefaultRules();
        var raw = await db.Set<Setting>().AsNoTracking()
            .Where(s => s.BranchId == DefaultBranch.Id && s.Key == ReminderConfigKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);

        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var saved = JsonSerializer.Deserialize<StoredReminderConfig>(raw, JsonOptions);
                if (saved is not null && !string.IsNullOrWhiteSpace(saved.SendTime))
                {
                    if (saved.Enabled is not null)
                    {
                        foreach (var r in rules)
                        {
                            if (saved.Enabled.TryGetValue(r.Key, out var enabled))
                                r.Enabled = enabled;
                        }
                    }

                    return new ReminderConfigDto(rules, saved.SendTime, saved.TemplateText, isEngineActive);
                }
            }
            catch { }
        }

        return new ReminderConfigDto(
            rules,
            "09:00",
            "Bonjour {nom}, vos vêtements (ticket {ticket}) sont prêts. Passez les récupérer avant le {date}. NyangoPress",
            isEngineActive);
    }

    private static async Task<List<CampaignBatchDto>> LoadHistoryAsync(AppDbContext db, CancellationToken ct)
    {
        var raw = await db.Set<Setting>().AsNoTracking()
            .Where(s => s.BranchId == DefaultBranch.Id && s.Key == CampaignHistoryKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);

        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                return JsonSerializer.Deserialize<List<CampaignBatchDto>>(raw, JsonOptions) ?? [];
            }
            catch { }
        }

        return [];
    }

    private static async Task SaveSettingJsonAsync<T>(AppDbContext db, string key, T value, CancellationToken ct)
    {
        if (value is List<CampaignBatchDto> list)
        {
            var shrunk = list.ToList();
            var serialized = JsonSerializer.Serialize(shrunk, JsonOptions);
            while (shrunk.Count > 1 && serialized.Length > 1000)
            {
                shrunk.RemoveAt(shrunk.Count - 1);
                serialized = JsonSerializer.Serialize(shrunk, JsonOptions);
            }
            await UpsertSettingAsync(db, key, serialized, ct);
            return;
        }

        var json = JsonSerializer.Serialize(value, JsonOptions);
        if (json.Length > 1000)
            throw new InvalidOperationException($"Paramètre {key} trop volumineux ({json.Length} car.).");

        await UpsertSettingAsync(db, key, json, ct);
    }

    private static async Task UpsertSettingAsync(AppDbContext db, string key, string value, CancellationToken ct)
    {
        var setting = await db.Set<Setting>()
            .FirstOrDefaultAsync(s => s.BranchId == DefaultBranch.Id && s.Key == key, ct);

        if (setting is null)
        {
            db.Set<Setting>().Add(new Setting { BranchId = DefaultBranch.Id, Key = key, Value = value });
        }
        else
        {
            setting.Value = value;
        }

        await db.SaveChangesAsync(ct);
    }
}
