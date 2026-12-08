using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Orders;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Infrastructure.Documents;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Customers;
using NyangoPress.Shared.Orders;

namespace NyangoPress.IntegrationTests;

public sealed class OrdersDocumentsAndStorageIntegrationTests : IClassFixture<DesktopHostTestFixture>
{
    private readonly DesktopHostTestFixture _fx;

    public OrdersDocumentsAndStorageIntegrationTests(DesktopHostTestFixture fx) => _fx = fx;

    [Fact]
    public async Task GarmentCreation_WithCustomBase64Image_SavesFileAndGeneratesAllServicePrices()
    {
        // PNG minimal 1x1 valide
        const string tinyPngBase64 = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=";
        var uniqueCode = $"GAND_{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";

        var saved = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<CatalogService>().SaveGarmentAsync(null, new UpsertCatalogGarmentRequest(
                uniqueCode,
                "Gandoura Broderie Royale",
                "Royal Embroidered Gandoura",
                "Tenues Traditionnelles",
                "Checkroom",
                true,
                tinyPngBase64,
                4000m)));

        saved.IsSuccess.Should().BeTrue();
        saved.Value!.ImageUrl.Should().NotStartWith("/api/files/");
        saved.Value.ImageUrl.Should().NotStartWith("data:image/");

        var bundle = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<CatalogService>().GetBundleAsync(activeOnly: true));

        var garmentPrices = bundle.Prices.Where(p => p.GarmentTypeId == saved.Value.Id).ToList();
        garmentPrices.Count.Should().BeGreaterThanOrEqualTo(3);
        garmentPrices.All(p => p.BasePrice >= 500m).Should().BeTrue();
    }

    [Fact]
    public async Task FullOrderLifecycle_UniqueCodes_ThreePdfs_StorageRacks_AndPickupExpiringTracking()
    {
        var cust = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<ICustomerService>().CreateAsync(new CreateCustomerRequest(
                CustomerType.Individual,
                "Amina Test Royal",
                $"+23769{Random.Shared.Next(1000000, 9999999)}",
                null,
                "amina.royal@nyangopress.cm",
                "Bonapriso, Douala",
                null,
                PreferredLanguage.Fr,
                true, true, true, true, true)));

        cust.IsSuccess.Should().BeTrue();

        var created = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().CreateAsync(new CreateOrderRequest(
                cust.Value!.Id,
                DeliveryOption.StorePickup,
                null,
                null,
                false,
                null,
                1000m,
                null,
                true,
                "Test complet Pur Desktop",
                [
                    new CreateOrderItemRequest("SUIT", "DRY_CLEAN", false, false, "Noir", "Hugo", null, null, null),
                    new CreateOrderItemRequest("SHIRT", "WASH_IRON", false, false, "Blanc", null, null, null, null)
                ])));

        created.IsSuccess.Should().BeTrue();
        var order = created.Value!;

        // Codes uniques, libellé unique & QR unique
        order.TicketNumber.Should().StartWith("NP-");
        order.InvoiceNumber.Should().StartWith("FAC-");
        order.ReceiptNumber.Should().StartWith("REC-");
        order.DocumentLabel.Should().Contain(order.InvoiceNumber).And.Contain(order.TicketNumber);
        order.DocumentQrCode.Should().StartWith("NYP-DOC|");
        order.TrackingToken.Should().NotBeNullOrWhiteSpace();
        order.IsTrackingExpired.Should().BeFalse();

        // Génération réelle des 3 PDF (QuestPDF)
        var (inv, tkt, tags) = await _fx.ExecuteAsync(async sp =>
        {
            var docs = sp.GetRequiredService<DocumentService>();
            return (
                await docs.GenerateInvoicePdfAsync(order.Id),
                await docs.GenerateThermalTicketPdfAsync(order.Id),
                await docs.GenerateGarmentTagsPdfAsync(order.Id));
        });

        inv.Should().NotBeNull();
        tkt.Should().NotBeNull();
        tags.Should().NotBeNull();
        Encoding.ASCII.GetString(inv!.Value.Pdf, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(tkt!.Value.Pdf, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(tags!.Value.Pdf, 0, 5).Should().Be("%PDF-");
        inv.Value.Pdf.Length.Should().BeGreaterThan(4000);

        // Création de portants en masse + rangement automatique & manuel + libération
        var bulk = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().BulkCreateStorageLocationsAsync(
                new BulkCreateStorageLocationsRequest("Z", "09", 1, 4)));
        bulk.IsSuccess.Should().BeTrue();
        bulk.Value!.Count.Should().Be(4);

        var firstItem = order.Items[0];
        var secondItem = order.Items[1];

        // Avancer les pièces jusqu'à QualityCheck puis ranger
        await _fx.ExecuteAsync(async sp =>
        {
            var svc = sp.GetRequiredService<IOrderService>();
            foreach (var it in order.Items)
            {
                await svc.AdvanceItemStatusAsync(it.Id, new AdvanceItemStatusRequest(ItemStatus.Sorted));
                await svc.AdvanceItemStatusAsync(it.Id, new AdvanceItemStatusRequest(ItemStatus.InTreatment, TreatmentSubStep.Washing));
                await svc.AdvanceItemStatusAsync(it.Id, new AdvanceItemStatusRequest(ItemStatus.QualityCheck));
            }
        });

        var unassigned = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().GetUnassignedStorageItemsAsync(order.TicketNumber));
        unassigned.Count.Should().Be(2);

        // Rangement auto sur le premier vêtement (passe en Ready automatiquement)
        var autoRes = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().AutoAssignStorageAsync(firstItem.Id));
        autoRes.IsSuccess.Should().BeTrue();
        autoRes.Value!.Status.Should().Be(ItemStatus.Ready);
        autoRes.Value.StorageLocationCode.Should().NotBeNullOrWhiteSpace();

        // Rangement manuel sur cintre précis pour le deuxième vêtement
        var targetRack = bulk.Value.First(r => r.Id != autoRes.Value.StorageLocationId);
        var manualRes = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().AssignStorageAsync(secondItem.Id, new AssignStorageRequest(targetRack.Id)));
        manualRes.IsSuccess.Should().BeTrue();
        manualRes.Value!.StorageLocationCode.Should().Be(targetRack.Code);

        // Retrait + règlement du solde => expiration automatique du lien de suivi !
        var readyOrder = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IOrderService>().GetByIdAsync(order.Id));
        readyOrder.Value!.Status.Should().Be(OrderStatus.Ready);

        var picked = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().PickupAsync(order.Id, new PickupOrderRequest(readyOrder.Value.BalanceFcfa, null)));
        picked.IsSuccess.Should().BeTrue();
        picked.Value!.Status.Should().Be(OrderStatus.Delivered);
        picked.Value.BalanceFcfa.Should().Be(0m);
        picked.Value.IsTrackingExpired.Should().BeTrue();
    }
}
