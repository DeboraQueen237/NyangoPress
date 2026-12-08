using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using NyangoPress.Api.Common;
using NyangoPress.Api.Endpoints.Auctions;
using NyangoPress.Api.Endpoints.Catalog;
using NyangoPress.Api.Endpoints.Customers;
using NyangoPress.Api.Endpoints.Delivery;
using NyangoPress.Api.Endpoints.Orders;
using NyangoPress.Api.Endpoints.Public;
using NyangoPress.Api.Hubs;
using NyangoPress.Api.Modules;
using NyangoPress.Application.Auctions;
using NyangoPress.Application.Common;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Delivery;
using NyangoPress.Application.Identity;
using NyangoPress.Application.Notifications;
using NyangoPress.Application.Orders;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Identity;
using NyangoPress.Infrastructure.Auctions;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Infrastructure.Common;
using NyangoPress.Infrastructure.Customers;
using NyangoPress.Infrastructure.Delivery;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Orders;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Infrastructure.Seed;
using NyangoPress.Shared.Common;
using IdentityRoles = NyangoPress.Domain.Identity.Roles;
using SharedRoles = NyangoPress.Shared.Common.Roles;

namespace NyangoPress.Api.Extensions;

/// <summary>
/// Module Dev 2 : Clients (M03), Commandes & Production & Stockage (M05),
/// Livraison & GPS (M09), Portail suivi public (M14), Enchères (INN-01).
/// Découvert automatiquement par ModuleCatalog sans modifier Program.cs.
/// </summary>
public sealed class Dev2Module : IModule
{
    public int Order => 60;

    public void AddServices(WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services.AddValidatorsFromAssemblyContaining<CreateCustomerValidator>();
        services.AddScoped<IUnitOfWork, AppDbContextUnitOfWork>();

        if (!services.Any(s => s.ServiceType == typeof(INotificationService)))
        {
            services.AddNotificationsModule(builder.Configuration);
        }

        services.AddScoped<IPricingService, CatalogPricingService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<GarmentRecognitionService>();
        services.AddScoped<ISequenceGenerator, SequenceGenerator>();

        // M03 Clients
        services.AddScoped<ICustomerStore, CustomerStore>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ICustomerImportExportService, CustomerImportExportService>();

        // M05 Commandes, Production & Stockage
        services.AddScoped<IOrderStore, OrderStore>();
        services.AddScoped<IOrderQueries, OrderQueries>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddSingleton<IQrCodeService, QrCodeService>();
        services.AddScoped<DocumentService>();

        // M09 Livraison & M14 Portail Public
        services.AddScoped<IDeliveryStore, DeliveryStore>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IPublicTrackingService, PublicTrackingService>();

        // INN-01 Non réclamés & Enchères
        services.AddScoped<IAuctionStore, AuctionStore>();
        services.AddScoped<IAuctionService, AuctionService>();

        // Seeders Dev 2 & Catalogue / Équipements
        services.AddScoped<ISeeder, Dev2StaffSeeder>();
        services.AddScoped<ISeeder, CatalogSeeder>();
        services.AddScoped<ISeeder, EquipmentAndOperationsSeeder>();
        services.AddScoped<ISeeder, Dev2Seeder>();

        // SignalR temps réel
        services.AddSignalR();
        services.AddScoped<IRealtimeNotifier, SignalRRealtimeNotifier>();
    }

    public void MapEndpoints(WebApplication app)
    {
        app.MapCustomerEndpoints();
        app.MapCatalogEndpoints();
        app.MapOrdersModuleEndpoints();
        app.MapDeliveryEndpoints();
        app.MapAuctionEndpoints();
        app.MapPublicTrackingEndpoints();

        app.MapHub<OrdersHub>("/hubs/orders").AllowAnonymous();
        app.MapHub<DeliveryHub>("/hubs/delivery").AllowAnonymous();

        // Raccourci de démonstration activé uniquement en développement / test (jamais en production).
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            app.MapPost("/api/auth/demo-login", async (
                [FromBody] DemoLoginRequest request,
                UserManager<AppUser> userManager,
                ITokenService tokenService) =>
            {
                var role = SharedRoles.FromAlias(request.RoleCode);
                if (!IdentityRoles.All.Contains(role, StringComparer.OrdinalIgnoreCase))
                {
                    return Results.Problem(title: "Rôle de démonstration inconnu.", statusCode: StatusCodes.Status400BadRequest);
                }

                var canonicalRole = IdentityRoles.All.First(r => r.Equals(role, StringComparison.OrdinalIgnoreCase));
                var usersInRole = await userManager.GetUsersInRoleAsync(canonicalRole);
                var demoUser = usersInRole.FirstOrDefault(u => u.IsActive);

                var userId = demoUser?.Id ?? Guid.CreateVersion7();
                var userName = demoUser?.UserName ?? $"demo-{canonicalRole.ToLowerInvariant()}";
                var fullName = request.DisplayName ?? demoUser?.FullName ?? canonicalRole switch
                {
                    IdentityRoles.Cashier => "Debora (Caisse)",
                    IdentityRoles.Operator => "Atelier Production",
                    IdentityRoles.Driver => "Moussa Livreur",
                    IdentityRoles.Manager => "Claire Manager",
                    IdentityRoles.Admin => "Admin Pressing",
                    _ => "Client NyangoPress"
                };
                var email = demoUser?.Email ?? $"{canonicalRole.ToLowerInvariant()}@nyangopress.cm";
                var branchId = demoUser?.BranchId ?? DefaultBranch.Id;

                var token = tokenService.CreateAccessToken(
                    new TokenSubject(userId, userName, fullName, canonicalRole, branchId, false));

                var defaultRoute = canonicalRole switch
                {
                    IdentityRoles.Operator => "/production",
                    IdentityRoles.Driver => "/driver",
                    IdentityRoles.Customer => "/suivi",
                    IdentityRoles.Cashier => "/orders/new",
                    _ => "/dashboard"
                };

                return Results.Ok(new Shared.Common.AuthResponse(
                    token.Token,
                    token.ExpiresAt,
                    new UserInfoDto(userId, fullName, email, canonicalRole, branchId, defaultRoute)));
            }).AllowAnonymous().WithTags("Authentification");
        }
    }

    private sealed class AppDbContextUnitOfWork(AppDbContext db) : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
    }
}
