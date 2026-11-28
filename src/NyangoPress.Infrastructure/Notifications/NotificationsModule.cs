using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Notifications.Channels;

namespace NyangoPress.Infrastructure.Notifications;

/// <summary>
/// Extensions de module (règle 4.2), appelées une seule fois dans Program.cs par Dev 1 :
///     builder.Services.AddNotificationsModule(builder.Configuration);
///     builder.Services.AddInventoryModule(builder.Configuration);
///
/// Notifications:UseFake = true (par défaut) : FakeNotificationService, rien n'est envoyé, pas de Hangfire.
/// Notifications:UseFake = false : moteur réel (outbox + Hangfire + e-mail ; WhatsApp/SMS factices jusqu'au J3).
/// </summary>
public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ITemplateRenderer, TemplateRenderer>();
        services.TryAddScoped<IContactPreferenceProvider, NoContactPreferenceProvider>();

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
        services.AddScoped<INotificationChannelSender>(sp =>
            new FakeChannel(NotificationChannel.WhatsApp, sp.GetRequiredService<ILogger<FakeChannel>>())); // J3 : WhatsAppChannel
        services.AddScoped<INotificationChannelSender>(sp =>
            new FakeChannel(NotificationChannel.Sms, sp.GetRequiredService<ILogger<FakeChannel>>()));      // J3 : SmsChannel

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

    public static IServiceCollection AddInventoryModule(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration.GetValue("Inventory:UseFake", defaultValue: true))
            services.AddSingleton<IStockService, FakeStockService>();
        else
            throw new NotSupportedException("Implémentation réelle des stocks prévue en J3.");

        return services;
    }
}
