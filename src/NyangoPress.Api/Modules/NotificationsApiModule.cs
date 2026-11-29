using NyangoPress.Api.Endpoints.Inventory;
using NyangoPress.Api.Endpoints.Notifications;
using NyangoPress.Api.Endpoints.Suppliers;
using NyangoPress.Application.Inventory;
using NyangoPress.Infrastructure.Notifications;

namespace NyangoPress.Api.Modules;

/// <summary>
/// Module de Dev 5 (notifications, stocks, fournisseurs), découvert automatiquement par ModuleCatalog :
/// aucune modification de Program.cs n'est nécessaire.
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
    }

    public void MapEndpoints(WebApplication app)
    {
        app.MapNotificationsModule();
        app.MapInventoryModule();
        app.MapSuppliersModule();
    }
}
