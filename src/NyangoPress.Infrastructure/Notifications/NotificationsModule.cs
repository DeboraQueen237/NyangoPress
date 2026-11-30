using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Equipment;
using NyangoPress.Application.Forecasting;
using NyangoPress.Application.Imports;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Knowledge;
using NyangoPress.Application.Notifications;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Equipment;
using NyangoPress.Infrastructure.Forecasting;
using NyangoPress.Infrastructure.Imports;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Knowledge;
using NyangoPress.Infrastructure.Notifications.Channels;
using NyangoPress.Infrastructure.Suppliers;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Extensions de module (règle 4.2), appelées une seule fois dans Program.cs par Dev 1 :
///     builder.Services.AddNotificationsModule(builder.Configuration);
///     builder.Services.AddInventoryModule(builder.Configuration);
///
/// Notifications:UseFake = true (par défaut) : FakeNotificationService, rien n'est envoyé, pas de Hangfire.
/// Notifications:UseFake = false : moteur réel (outbox + Hangfire + e-mail + SMS/WhatsApp si configurés).
/// </summary>
public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ITemplateRenderer, TemplateRenderer>();
        // Préférences réelles des clients (ContactPreference, Dev 2).
        services.TryAddScoped<IContactPreferenceProvider, CustomerContactPreferenceProvider>();
        // Temps réel : remplacé par l'implémentation SignalR de l'Api (sinon, aucun push).
        services.TryAddSingleton<IInAppPushNotifier, NoInAppPushNotifier>();

        if (configuration.GetValue("Notifications:UseFake", defaultValue: true))
        {
            services.AddSingleton<FakeNotificationService>();
            services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<FakeNotificationService>());
            return services;
        }

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));

        services.AddScoped<NotificationComposer>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<OutboxProcessor>();

        // Canaux
        services.AddScoped<INotificationChannelSender, EmailChannel>();
        services.AddScoped<INotificationChannelSender, InAppChannel>();

        var mirrorToMailpit = configuration.GetValue("Notifications:MirrorToMailpitWhenUnconfigured", defaultValue: false);

        // WhatsApp : Meta Cloud API si configuré (User Secrets), sinon relais Mailpit en dev ou canal factice.
        services.Configure<WhatsAppOptions>(configuration.GetSection(WhatsAppOptions.SectionName));
        if (!string.IsNullOrWhiteSpace(configuration.GetValue<string>("WhatsApp:AccessToken")))
            services.AddScoped<INotificationChannelSender, WhatsAppChannel>();
        else if (mirrorToMailpit)
            services.AddScoped<INotificationChannelSender>(sp => new LocalDevMirrorChannel(
                NotificationChannel.WhatsApp,
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SmtpOptions>>(),
                sp.GetRequiredService<ILogger<LocalDevMirrorChannel>>()));
        else
            services.AddScoped<INotificationChannelSender>(sp =>
                new FakeChannel(NotificationChannel.WhatsApp, sp.GetRequiredService<ILogger<FakeChannel>>()));

        // SMS : Africa's Talking si une clé API est configurée (User Secrets), sinon relais Mailpit en dev ou canal factice.
        services.Configure<SmsOptions>(configuration.GetSection(SmsOptions.SectionName));
        services.AddScoped<SmsDeliveryReports>();
        if (!string.IsNullOrWhiteSpace(configuration.GetValue<string>("Sms:ApiKey")))
            services.AddScoped<INotificationChannelSender, SmsChannel>();
        else if (mirrorToMailpit)
            services.AddScoped<INotificationChannelSender>(sp => new LocalDevMirrorChannel(
                NotificationChannel.Sms,
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SmtpOptions>>(),
                sp.GetRequiredService<ILogger<LocalDevMirrorChannel>>()));
        else
            services.AddScoped<INotificationChannelSender>(sp =>
                new FakeChannel(NotificationChannel.Sms, sp.GetRequiredService<ILogger<FakeChannel>>()));

        // Hangfire, stocké dans la même base PostgreSQL (schéma « hangfire », créé automatiquement)
        var connectionName = configuration.GetValue("Notifications:ConnectionStringName", "DefaultConnection")!;
        var connectionString = configuration.GetConnectionString(connectionName)
            ?? throw new InvalidOperationException(
                $"Chaîne de connexion « {connectionName} » introuvable pour Hangfire (Notifications:ConnectionStringName).");

        services.AddHangfire(config => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(connectionString)));
        services.AddHangfireServer(options => options.WorkerCount = 2);

        services.AddHostedService<NotificationsStartup>();
        return services;
    }

    /// <summary>
    /// Stocks, fournisseurs et bons de commande (J3 : implémentation réelle, en base).
    /// Inventory:UseFake = true remet uniquement les données d'exemple pour IStockService (Dev 3 / Dev 4).
    /// IOperatorContext (auteur des mouvements) est fourni par l'Api.
    /// </summary>
    public static IServiceCollection AddInventoryModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JobsOptions>(configuration.GetSection(JobsOptions.SectionName));
        services.AddSingleton<JobClock>();
        services.AddScoped<IStockAlertNotifier, StockAlertNotifier>();
        services.AddScoped<PickupReminderJob>();
        services.AddScoped<AbandonedOrdersJob>();
        services.AddScoped<LowStockJob>();

        services.AddScoped<StockService>();
        services.AddScoped<IProductService>(sp => sp.GetRequiredService<StockService>());

        if (configuration.GetValue("Inventory:UseFake", defaultValue: false))
            services.AddSingleton<IStockService, FakeStockService>();
        else
            services.AddScoped<IStockService>(sp => sp.GetRequiredService<StockService>());

        services.AddScoped<ISupplierService, SupplierService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();

        // J5-J7 : réappro, inventaires, import CSV, équipements, détachage, prévision, relances.
        services.AddScoped<ManagerDirectory>();
        services.AddScoped<IReorderService, ReorderService>();
        services.AddScoped<IInventorySessionService, InventorySessionService>();
        services.AddScoped<IProductImportService, ProductCsvImporter>();
        services.AddScoped<IEquipmentService, EquipmentService>();
        services.AddScoped<IStainGuideService, StainGuideService>();
        services.AddScoped<IAffluenceForecastService, AffluenceForecastService>();
        services.AddScoped<EquipmentMaintenanceJob>();
        services.AddScoped<InactiveCustomersJob>();
        services.AddHostedService<KnowledgeStartup>(); // fiches de détachage par défaut si la table est vide
        return services;
    }
}
