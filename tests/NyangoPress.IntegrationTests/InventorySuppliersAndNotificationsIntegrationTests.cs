using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Knowledge;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Infrastructure.Jobs;
using NyangoPress.Infrastructure.Notifications;

namespace NyangoPress.IntegrationTests;

public sealed class InventorySuppliersAndNotificationsIntegrationTests : IClassFixture<DesktopHostTestFixture>
{
    private readonly DesktopHostTestFixture _fx;

    public InventorySuppliersAndNotificationsIntegrationTests(DesktopHostTestFixture fx) => _fx = fx;

    [Fact]
    public async Task StockMovement_PurchaseOrderPdf_ReceiveStock_AndStainGuideWorkEndToEnd()
    {
        var supplier = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<ISupplierService>().CreateAsync(new SaveSupplierCommand(
                "ChimiePro Cameroun",
                "Jean Fournisseur",
                "ventes@chimiepro.cm",
                "+237699112233",
                "+237699112233",
                "Zone Industrielle Bassa",
                2)));

        var product = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IProductService>().CreateAsync(new CreateProductCommand(
                "Lessive Royale Concentrée",
                $"SKU-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                "L",
                10m,
                25m,
                3500m,
                supplier.Id,
                12m)));

        // Sortie de stock franchissant le seuil
        var mv = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IStockService>().RecordMovementAsync(
                new RecordStockMovementCommand(product.Id, StockMovementType.Consumption, -5m, "Atelier lavage")));
        mv.QuantityAfter.Should().Be(7m);

        var below = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IStockService>().GetProductsAsync(onlyBelowThreshold: true));
        below.Should().Contain(p => p.Id == product.Id);

        // Bon de commande fournisseur + génération PDF réelle + réception stock
        var po = await _fx.ExecuteAsync(async sp =>
        {
            var poSvc = sp.GetRequiredService<IPurchaseOrderService>();
            var created = await poSvc.CreateDraftAsync(new CreatePurchaseOrderCommand(
                supplier.Id,
                DateOnly.FromDateTime(DateTime.Today.AddDays(2)),
                "Réappro urgent",
                [new PurchaseOrderLineInput(product.Id, 20m, 3500m)]));
            await poSvc.SendToSupplierAsync(created.Id);
            return created;
        });

        var poPdf = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<DocumentService>().GeneratePurchaseOrderPdfAsync(po.Id));
        poPdf.Should().NotBeNull();
        Encoding.ASCII.GetString(poPdf!.Value.Pdf, 0, 5).Should().Be("%PDF-");

        var received = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IPurchaseOrderService>().ReceiveAsync(
                new ReceivePurchaseOrderCommand(po.Id, [new ReceivedLineInput(product.Id, 20m)])));
        received.Status.Should().Be(PurchaseOrderStatus.Received);

        var refreshedProduct = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IStockService>().GetProductAsync(product.Id));
        refreshedProduct!.QuantityOnHand.Should().Be(27m);

        // Guide détachage + jobs automatiques + Outbox
        var stains = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IStainGuideService>().SearchAsync("vin", null));
        stains.Should().NotBeEmpty();

        await _fx.ExecuteAsync(async sp =>
        {
            await sp.GetRequiredService<LowStockJob>().RunAsync(CancellationToken.None);
            await sp.GetRequiredService<PickupReminderJob>().SendReadyNoticesAsync(CancellationToken.None);
            await sp.GetRequiredService<OutboxProcessor>().ProcessPendingAsync(CancellationToken.None);
        });
    }
}
