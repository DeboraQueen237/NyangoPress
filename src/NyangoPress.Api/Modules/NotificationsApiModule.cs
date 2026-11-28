using NyangoPress.Api.Endpoints.Notifications;
using NyangoPress.Infrastructure.Notifications;

namespace NyangoPress.Api.Modules;

/// <summary>
/// Module Dev 5 : notifications (M07) et stocks (M10).
/// Découvert automatiquement par ModuleCatalog : aucune modification de Program.cs nécessaire.
/// </summary>
public sealed class NotificationsApiModule : IModule
{
    // Après le CoreModule (0) qui enregistre AppDbContext.
    public int Order => 50;

    public void AddServices(WebApplicationBuilder builder)
    {
        builder.Services.AddNotificationsModule(builder.Configuration);
        builder.Services.AddInventoryModule(builder.Configuration);
    }

    public void MapEndpoints(WebApplication app)
    {
        app.MapNotificationsModule();
    }
}