using Microsoft.AspNetCore.Authentication.JwtBearer;
using NyangoPress.Api.Endpoints.Equipment;
using NyangoPress.Api.Endpoints.Forecasting;
using NyangoPress.Api.Endpoints.Inventory;
using NyangoPress.Api.Endpoints.Knowledge;
using NyangoPress.Api.Endpoints.Notifications;
using NyangoPress.Api.Endpoints.Suppliers;
using NyangoPress.Api.Hubs;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Notifications;
using NyangoPress.Infrastructure.Notifications;

namespace NyangoPress.Api.Modules;

/// <summary>
/// Module de Dev 5 (notifications, stocks, fournisseurs, équipements, détachage, prévisions),
/// découvert automatiquement par ModuleCatalog : aucune modification de Program.cs n'est nécessaire.
/// </summary>
public sealed class NotificationsApiModule : IModule
{
    public int Order => 50;

    public void AddServices(WebApplicationBuilder builder)
    {
        builder.Services.AddNotificationsModule(builder.Configuration);
        builder.Services.AddInventoryModule(builder.Configuration);

        // Auteur des mouvements de stock = utilisateur du jeton JWT.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IOperatorContext, HttpOperatorContext>();

        // Centre de notifications en temps réel (SignalR). Remplace NoInAppPushNotifier (TryAdd dans le module).
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<IInAppPushNotifier, SignalRInAppPushNotifier>();

        // Les WebSockets ne peuvent pas envoyer d'en-tête Authorization : le client passe le jeton
        // dans ?access_token=..., accepté UNIQUEMENT pour /hubs/notifications. On complète la
        // configuration JWT de Dev 1 sans la remplacer (l'éventuel OnMessageReceived existant est conservé).
        builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Events ??= new JwtBearerEvents();
            var previous = options.Events.OnMessageReceived;
            options.Events.OnMessageReceived = async context =>
            {
                if (previous is not null) await previous(context);
                if (string.IsNullOrEmpty(context.Token)
                    && context.HttpContext.Request.Path.StartsWithSegments(NotificationsHub.Path)
                    && context.Request.Query["access_token"].ToString() is { Length: > 0 } token)
                {
                    context.Token = token;
                }
            };
        });
    }

    public void MapEndpoints(WebApplication app)
    {
        app.MapNotificationsModule();
        app.MapCampaignsModule();
        app.MapNotificationCenter();
        app.MapHub<NotificationsHub>(NotificationsHub.Path);

        app.MapInventoryModule();
        app.MapStockTools();
        app.MapSuppliersModule();
        app.MapEquipmentModule();
        app.MapStainGuide();
        app.MapForecasts();
    }
}
