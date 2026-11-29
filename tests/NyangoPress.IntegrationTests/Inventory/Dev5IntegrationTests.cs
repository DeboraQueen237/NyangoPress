using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Knowledge;
using NyangoPress.Application.Notifications;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Knowledge;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Application.Identity;
using NyangoPress.Domain.Common;
using DomainRoles = NyangoPress.Domain.Identity.Roles;
using NyangoPress.Infrastructure.Audit;
using NyangoPress.Infrastructure.Knowledge;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Infrastructure.Seed;
using NyangoPress.Shared.Common;
using Xunit;

namespace NyangoPress.IntegrationTests.Inventory;

public sealed class Dev5ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"nyangopress-dev5-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Port=5433;Database=nyangopress_test;Username=nyango;Password=test",
                ["Jwt:Key"] = "NYANGOPRESS_TEST_JWT_SIGNING_KEY_AT_LEAST_64_CHARS_LONG_FOR_HMAC_SHA256",
                ["Database:AutoMigrate"] = "false",
                ["Notifications:UseFake"] = "true",
                ["Inventory:UseFake"] = "false" // Utiliser la vraie base SQLite de test !
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                options.UseSqlite($"Data Source={_dbPath}");
                options.AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
            });
        });
    }

    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();

        if (!await db.Set<StainGuideEntry>().AnyAsync())
        {
            db.Set<StainGuideEntry>().AddRange(StainGuideSeed.All());
            await db.SaveChangesAsync();
        }
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (File.Exists(_dbPath))
        {
            try { File.Delete(_dbPath); } catch { }
        }
    }
}

public sealed class Dev5IntegrationTests : IClassFixture<Dev5ApiFactory>
{
    private readonly Dev5ApiFactory _factory;

    public Dev5IntegrationTests(Dev5ApiFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateAuthenticatedClient(string role = DomainRoles.Manager)
    {
        var client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var subject = new TokenSubject(Guid.NewGuid(), "dev5-test-user", "Dev 5 Tester", role, NyangoPress.Domain.Common.DefaultBranch.Id, false);
        var token = tokens.CreateAccessToken(subject).Token;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task StockAndMovement_Flow_WorksEndToEnd()
    {
        var client = CreateAuthenticatedClient(DomainRoles.Manager);

        // 1. Créer un produit consommable
        var sku = $"TEST-SKU-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var createCmd = new CreateProductCommand(
            Name: "Lessive Test Integration",
            Sku: sku,
            Unit: "L",
            MinThreshold: 10m,
            ReorderQuantity: 25m,
            UnitCost: 1500m,
            DefaultSupplierId: null,
            InitialQuantity: 15m);

        var createRes = await client.PostAsJsonAsync("/api/stock/products", createCmd);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created,
            await createRes.Content.ReadAsStringAsync());
        var created = await createRes.Content.ReadFromJsonAsync<ProductStockDto>();
        created.Should().NotBeNull();
        created!.Name.Should().Be("Lessive Test Integration");
        created.QuantityOnHand.Should().Be(15m);

        var duplicateRes = await client.PostAsJsonAsync("/api/stock/products", createCmd);
        duplicateRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 2. Enregistrer une sortie de stock (consommation)
        var movRes = await client.PostAsJsonAsync($"/api/stock/products/{created.Id}/movements", new
        {
            Type = StockMovementType.Consumption,
            Quantity = -6m,
            Reason = "Consommation banc de lavage"
        });
        movRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var mov = await movRes.Content.ReadFromJsonAsync<StockMovementDto>();
        mov.Should().NotBeNull();
        mov!.QuantityAfter.Should().Be(9m); // 15 - 6 = 9

        // 3. Vérifier que le produit est maintenant sous le seuil (9 < 10)
        var updatedProductRes = await client.GetAsync($"/api/stock/products/{created.Id}");
        updatedProductRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updatedProductRes.Content.ReadFromJsonAsync<ProductStockDto>();
        updated.Should().NotBeNull();
        updated!.QuantityOnHand.Should().Be(9m);
        updated.IsBelowThreshold.Should().BeTrue();
    }

    [Fact]
    public async Task SupplierAndPurchaseOrder_Lifecycle_WorksEndToEnd()
    {
        var client = CreateAuthenticatedClient(Roles.Manager);

        // 1. Créer un fournisseur
        var supCmd = new SaveSupplierCommand(
            Name: $"Fournisseur Test {Guid.NewGuid():N}"[..20],
            ContactName: "M. Mbarga",
            Email: "contact@mbarga-fournitures.local",
            Phone: "+237670112233",
            WhatsApp: "+237670112233",
            Address: "Akwa, Douala",
            LeadTimeDays: 4);

        var createSupRes = await client.PostAsJsonAsync("/api/suppliers", supCmd);
        createSupRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var supplier = await createSupRes.Content.ReadFromJsonAsync<SupplierDto>();
        supplier.Should().NotBeNull();

        // 2. Créer un produit pour le bon de commande
        var sku = $"PO-SKU-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var prodRes = await client.PostAsJsonAsync("/api/stock/products", new CreateProductCommand(
            Name: "Détachant Rust-Off",
            Sku: sku,
            Unit: "Flacon",
            MinThreshold: 5m,
            ReorderQuantity: 10m,
            UnitCost: 2500m,
            DefaultSupplierId: supplier!.Id,
            InitialQuantity: 2m));
        var targetProduct = await prodRes.Content.ReadFromJsonAsync<ProductStockDto>();

        // 3. Créer un bon de commande en brouillon
        var poCmd = new CreatePurchaseOrderCommand(
            SupplierId: supplier.Id,
            ExpectedDate: DateOnly.FromDateTime(DateTime.Today.AddDays(4)),
            Notes: "Commande urgente pour le weekend",
            Lines: new[]
            {
                new PurchaseOrderLineInput(targetProduct!.Id, Quantity: 20m, UnitPrice: 2500m)
            });

        var createPoRes = await client.PostAsJsonAsync("/api/purchase-orders", poCmd);
        createPoRes.StatusCode.Should().Be(HttpStatusCode.Created,
            await createPoRes.Content.ReadAsStringAsync());
        var po = await createPoRes.Content.ReadFromJsonAsync<PurchaseOrderDto>();
        po.Should().NotBeNull();
        po!.Status.Should().Be(PurchaseOrderStatus.Draft);
        po.Lines.Should().HaveCount(1);
        po.Lines[0].QuantityOrdered.Should().Be(20m);

        // 4. Envoyer le bon de commande au fournisseur
        var sendRes = await client.PostAsync($"/api/purchase-orders/{po.Id}/send", null);
        sendRes.StatusCode.Should().Be(HttpStatusCode.Accepted);

        // 5. Réceptionner la commande (met à jour le stock)
        var receiveRes = await client.PostAsJsonAsync($"/api/purchase-orders/{po.Id}/receive", new
        {
            Lines = new[]
            {
                new { ProductId = targetProduct.Id, QuantityReceived = 20m }
            }
        });
        receiveRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var receivedPo = await receiveRes.Content.ReadFromJsonAsync<PurchaseOrderDto>();
        receivedPo!.Status.Should().Be(PurchaseOrderStatus.Received);

        // 6. Vérifier que la quantité en stock a bien augmenté de 20 (2 initial + 20 reçu = 22)
        var stockAfter = (await (await client.GetAsync($"/api/stock/products/{targetProduct.Id}")).Content.ReadFromJsonAsync<ProductStockDto>())!.QuantityOnHand;
        stockAfter.Should().Be(22m);
    }

    [Fact]
    public async Task StainGuide_Search_ReturnsRelevantProcedures()
    {
        var client = CreateAuthenticatedClient(Roles.Manager);

        var res = await client.GetAsync("/api/stain-guide?q=cafe");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await res.Content.ReadFromJsonAsync<List<StainGuideDto>>();
        list.Should().NotBeNull();
        list.Should().NotBeEmpty();
        list![0].Stain.ToLowerInvariant().Should().Contain("caf");
    }

    [Fact]
    public async Task NotificationCenter_And_FakeNotifications_AreIntegrated()
    {
        var fake = _factory.Services.GetRequiredService<FakeNotificationService>();
        fake.Should().NotBeNull();

        await fake.SendAsync(new NotificationRequest
        {
            TemplateKey = NotificationTemplateKeys.OrderReady,
            Recipient = NotificationRecipient.ForCustomer(Guid.NewGuid(), "M. Eto'o", "etoo@test.local", "+237699999999", "fr"),
            Variables = new Dictionary<string, string>
            {
                ["CustomerName"] = "Samuel Eto'o",
                ["TicketNumber"] = "T-10042",
                ["BranchName"] = "Nyango Bonanjo",
                ["OpeningHours"] = "08h - 19h"
            }
        });

        fake.Sent.Should().Contain(r => r.TemplateKey == NotificationTemplateKeys.OrderReady);
    }
}
