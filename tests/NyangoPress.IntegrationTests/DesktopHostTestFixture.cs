using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NyangoPress.Application.Auctions;
using NyangoPress.Application.Audit;
using NyangoPress.Application.Common;
using NyangoPress.Application.Common.Events;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Delivery;
using NyangoPress.Application.Employees;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Notifications;
using NyangoPress.Application.Orders;
using NyangoPress.Application.Settings;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Identity;
using NyangoPress.Infrastructure.Auctions;
using NyangoPress.Infrastructure.Audit;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Infrastructure.Common;
using NyangoPress.Infrastructure.Customers;
using NyangoPress.Infrastructure.Delivery;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Infrastructure.Identity;
using NyangoPress.Infrastructure.Knowledge;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Orders;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Infrastructure.Seed;
using NyangoPress.Infrastructure.Storage;

namespace NyangoPress.IntegrationTests;

public sealed class TestSessionContext : ICurrentUser, IOperatorContext
{
    public Guid? UserId { get; private set; } = Guid.Parse("00000000-0000-0000-0000-000000000101");
    public Guid BranchId { get; private set; } = DefaultBranch.Id;
    public string? UserName { get; private set; } = "admin";
    public string? Role { get; private set; } = Roles.Admin;
    public string? IpAddress => "127.0.0.1";
    public bool IsAuthenticated => UserId.HasValue;

    public bool IsInRole(string role)
        => !string.IsNullOrWhiteSpace(Role) && Role.Equals(role, StringComparison.OrdinalIgnoreCase);

    public bool HasAnyRole(params string[] roles)
        => IsAuthenticated && roles.Any(IsInRole);

    public void ActAs(string role, string userName, Guid? userId = null)
    {
        Role = role;
        UserName = userName;
        UserId = userId ?? Guid.CreateVersion7();
    }
}

public sealed class TestRealtimeBus : IRealtimeNotifier, IInAppPushNotifier
{
    public List<string> Events { get; } = [];

    public Task NotifyOrderUpdatedAsync(Guid orderId, string ticketNumber, CancellationToken ct = default)
    {
        Events.Add($"order:{ticketNumber}");
        return Task.CompletedTask;
    }

    public Task NotifyProductionItemChangedAsync(Guid orderId, Guid itemId, string newStatus, CancellationToken ct = default)
    {
        Events.Add($"item:{itemId}:{newStatus}");
        return Task.CompletedTask;
    }

    public Task NotifyDriverLocationAsync(
        Guid driverId, string driverName, Guid? deliveryOrderId, string? ticketNumber,
        double latitude, double longitude, DateTimeOffset recordedAt, CancellationToken ct = default)
    {
        Events.Add($"gps:{driverName}:{latitude:F4},{longitude:F4}");
        return Task.CompletedTask;
    }

    public Task NotifyDeliveryStatusChangedAsync(Guid deliveryOrderId, string ticketNumber, string status, CancellationToken ct = default)
    {
        Events.Add($"delivery:{ticketNumber}:{status}");
        return Task.CompletedTask;
    }

    public Task NotifyUserAsync(Guid userId, InAppNotificationDto notification, CancellationToken ct = default)
    {
        Events.Add($"inapp:{notification.Title}");
        return Task.CompletedTask;
    }
}

/// <summary>
/// Hôte d'intégration 100 % Desktop natif (zéro serveur Web / zéro ASP.NET Core / SQLite isolé par test).
/// Reproduit exactement l'injection de dépendances de NyangoPress.Desktop.
/// </summary>
public sealed class DesktopHostTestFixture : IAsyncLifetime
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"nyangopress-int-{Guid.NewGuid():N}");
    private IHost _host = null!;

    public TestSessionContext Session { get; } = new();
    public TestRealtimeBus Realtime { get; } = new();
    public string StorageRoot => Path.Combine(_tempDir, "storage");
    public IServiceProvider Services => _host.Services;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_tempDir);
        Directory.CreateDirectory(StorageRoot);
        var dbPath = Path.Combine(_tempDir, "nyangopress-test.db");

        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:RootPath"] = StorageRoot,
            ["Notifications:UseFake"] = "false",
            ["Notifications:MirrorToMailpitWhenUnconfigured"] = "false",
            ["Inventory:UseFake"] = "false",
            ["Jobs:BranchName"] = "NyangoPress Test Desktop",
            ["Seed:AdminUserName"] = "admin",
            ["Seed:AdminEmail"] = "admin@nyangopress.cm",
            ["Seed:AdminPassword"] = "RoyalAtelier#2026",
            ["Seed:AdminFullName"] = "Administrateur Pressing"
        });

        var services = builder.Services;
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Session);
        services.AddSingleton<ICurrentUser>(Session);
        services.AddSingleton<IOperatorContext>(Session);
        services.AddSingleton(Realtime);
        services.AddSingleton<IRealtimeNotifier>(Realtime);
        services.AddSingleton<IInAppPushNotifier>(Realtime);

        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            options.UseSqlite($"Data Source={dbPath}");
            options.AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();

        services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
        services.AddSingleton<IFileStorage, LocalFileStorage>();

        services.AddNyangoIdentity();

        foreach (var type in typeof(CreateCustomerValidator).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>)))
                services.AddScoped(iface, type);
        }

        services.AddScoped<IPricingService, CatalogPricingService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<GarmentRecognitionService>();
        services.AddScoped<ISequenceGenerator, SequenceGenerator>();
        services.AddScoped<ICustomerStore, CustomerStore>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IOrderStore, OrderStore>();
        services.AddScoped<IOrderQueries, OrderQueries>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddSingleton<IQrCodeService, QrCodeService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<IDeliveryStore, DeliveryStore>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IPublicTrackingService, PublicTrackingService>();
        services.AddScoped<IAuctionStore, AuctionStore>();
        services.AddScoped<IAuctionService, AuctionService>();
        services.AddScoped<AuditQueryService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<ISettingsService>(sp => sp.GetRequiredService<SettingsService>());
        services.AddScoped<ProfileService>();

        services.AddHttpClient();
        services.AddNotificationsModule(builder.Configuration);
        services.AddInventoryModule(builder.Configuration);

        services.Configure<SeedOptions>(builder.Configuration.GetSection("Seed"));
        services.AddScoped<ISeeder, BranchSeeder>();
        services.AddScoped<ISeeder, IdentitySeeder>();
        services.AddScoped<ISeeder, Dev2StaffSeeder>();
        services.AddScoped<ISeeder, CatalogSeeder>();
        services.AddScoped<ISeeder, EquipmentAndOperationsSeeder>();
        services.AddScoped<ISeeder, Dev2Seeder>();
        services.AddScoped<DatabaseSeeder>();

        _host = builder.Build();

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureCreatedAsync();
            var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
            await seeder.SeedAsync(CancellationToken.None);
            if (!await db.Set<Domain.Knowledge.StainGuideEntry>().AnyAsync())
            {
                db.Set<Domain.Knowledge.StainGuideEntry>().AddRange(StainGuideSeed.All());
                await db.SaveChangesAsync();
            }
            await DefaultNotificationTemplatesSeedHelper.EnsureTemplatesAsync(db);
        }
    }

    public async Task<T> ExecuteAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public async Task ExecuteAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    public async Task DisposeAsync()
    {
        _host.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // Fichier temporaire verrouillé brièvement par l'OS
        }
        await Task.CompletedTask;
    }
}

internal static class DefaultNotificationTemplatesSeedHelper
{
    public static async Task EnsureTemplatesAsync(AppDbContext db)
    {
        var existing = await db.Set<Domain.Notifications.NotificationTemplate>().AnyAsync();
        if (existing) return;

        foreach (var t in Infrastructure.Notifications.Seed.DefaultNotificationTemplates.All())
            db.Set<Domain.Notifications.NotificationTemplate>().Add(t);

        await db.SaveChangesAsync();
    }
}
