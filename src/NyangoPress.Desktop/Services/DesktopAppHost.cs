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
using NyangoPress.Infrastructure.Auctions;
using NyangoPress.Infrastructure.Audit;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Infrastructure.Common;
using NyangoPress.Infrastructure.Customers;
using NyangoPress.Infrastructure.Delivery;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Infrastructure.Identity;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Orders;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Infrastructure.Seed;
using NyangoPress.Infrastructure.Storage;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Conteneur d'injection de dépendances 100 % Desktop (.NET Generic Host, zéro serveur Web/HTTP).
/// Connecte directement tous les services métier et les jobs automatiques à la base MySQL 8.0 partagée.
/// </summary>
public sealed class DesktopAppHost : IAsyncDisposable
{
    public IHost Host { get; }
    public DesktopSettings Settings { get; }
    public DesktopSessionContext Session { get; }
    public DesktopEventBus EventBus { get; }
    public LocalMySqlSupervisor MySqlSupervisor { get; }

    private DesktopAppHost(
        IHost host,
        DesktopSettings settings,
        DesktopSessionContext session,
        DesktopEventBus eventBus,
        LocalMySqlSupervisor mySqlSupervisor)
    {
        Host = host;
        Settings = settings;
        Session = session;
        EventBus = eventBus;
        MySqlSupervisor = mySqlSupervisor;
    }

    public IServiceProvider Services => Host.Services;

    public async Task<T> RunInScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public async Task RunInScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    public static DesktopAppHost Build(DesktopSettings settings)
    {
        var session = new DesktopSessionContext();
        var eventBus = new DesktopEventBus();
        var mySqlSupervisor = new LocalMySqlSupervisor();

        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = settings.MySqlConnectionString,
            ["Storage:RootPath"] = DesktopSettingsStore.StorageRoot,
            ["Notifications:UseFake"] = "false",
            ["Notifications:MirrorToMailpitWhenUnconfigured"] = "false",
            ["Inventory:UseFake"] = "false",
            ["Smtp:Host"] = settings.SmtpHost,
            ["Smtp:Port"] = settings.SmtpPort.ToString(),
            ["Smtp:Username"] = settings.SmtpUsername,
            ["Smtp:Password"] = settings.SmtpPassword,
            ["Smtp:FromAddress"] = settings.SmtpFromAddress,
            ["Smtp:FromName"] = "NyangoPress",
            ["Smtp:Security"] = settings.SmtpUseStartTls ? "StartTls" : "None",
            ["WhatsApp:PhoneNumberId"] = settings.WhatsAppPhoneNumberId,
            ["WhatsApp:AccessToken"] = settings.WhatsAppAccessToken,
            ["Sms:Username"] = settings.SmsUsername,
            ["Sms:ApiKey"] = settings.SmsApiKey,
            ["Jobs:BranchName"] = settings.StationName,
            ["Seed:AdminUserName"] = "admin",
            ["Seed:AdminEmail"] = "admin@nyangopress.cm",
            ["Seed:AdminPassword"] = "RoyalAtelier#2026",
            ["Seed:AdminFullName"] = "Administrateur Pressing"
        });

        var services = builder.Services;

        // Noyau Desktop & MySQL 8.0 direct (zéro HTTP / zéro ASP.NET Core)
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(settings);
        services.AddSingleton(session);
        services.AddSingleton<ICurrentUser>(session);
        services.AddSingleton<IOperatorContext>(session);
        services.AddSingleton(eventBus);
        services.AddSingleton<IRealtimeNotifier>(eventBus);
        services.AddSingleton<IInAppPushNotifier>(eventBus);
        services.AddSingleton(mySqlSupervisor);
        services.AddSingleton<DesktopAuthService>();

        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            options.UseMySQL(settings.MySqlConnectionString);
            options.AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();

        services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
        services.AddSingleton<IFileStorage, LocalFileStorage>();

        // Identité locale PBKDF2-SHA512 (directement sur MySQL)
        services.AddNyangoIdentity();

        // Validateurs FluentValidation & Services métier
        RegisterValidators(services);
        services.AddScoped<IPricingService, CatalogPricingService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<GarmentRecognitionService>();
        services.AddScoped<ISequenceGenerator, SequenceGenerator>();
        services.AddScoped<ICustomerStore, CustomerStore>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ICustomerImportExportService, CustomerImportExportService>();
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
        services.AddScoped<DesktopAccountService>();

        // Notifications automatiques, Outbox MySQL, Stocks, Fournisseurs, Équipements & Détachage
        services.AddHttpClient();
        services.AddNotificationsModule(builder.Configuration);
        services.AddInventoryModule(builder.Configuration);

        // Seeders métier
        services.Configure<SeedOptions>(builder.Configuration.GetSection("Seed"));
        services.AddScoped<ISeeder, BranchSeeder>();
        services.AddScoped<ISeeder, IdentitySeeder>();
        services.AddScoped<ISeeder, Dev2StaffSeeder>();
        services.AddScoped<ISeeder, CatalogSeeder>();
        services.AddScoped<ISeeder, EquipmentAndOperationsSeeder>();
        services.AddScoped<ISeeder, Dev2Seeder>();
        services.AddScoped<DatabaseSeeder>();

        var host = builder.Build();
        return new DesktopAppHost(host, settings, session, eventBus, mySqlSupervisor);
    }

    public async Task<(bool Ok, string StatusMessage)> InitializeAndStartAsync(CancellationToken ct = default)
    {
        var mysqlOk = await MySqlSupervisor.EnsureMySqlReachableAsync(
            Settings.MySqlConnectionString,
            Settings.AutoStartLocalMySql,
            ct);

        if (!mysqlOk)
            return (false, MySqlSupervisor.LastStatusMessage);

        await MySqlDatabaseBootstrapper.InitializeAsync(Host.Services, Settings.MySqlConnectionString, ct);
        await Host.StartAsync(ct);

        return (true, MySqlSupervisor.LastStatusMessage);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            await Host.StopAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            DesktopDiagnostics.LogInfo("Shutdown", "Arrêt rapide de l'hôte Desktop terminé.");
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError("Shutdown", ex);
        }

        Host.Dispose();
        MySqlSupervisor.Dispose();
    }

    private static void RegisterValidators(IServiceCollection services)
    {
        var assembly = typeof(CreateCustomerValidator).Assembly;
        foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            foreach (var iface in type.GetInterfaces()
                         .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>)))
            {
                services.AddScoped(iface, type);
            }
        }
    }
}
