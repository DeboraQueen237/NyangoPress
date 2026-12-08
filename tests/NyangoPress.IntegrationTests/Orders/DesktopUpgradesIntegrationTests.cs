using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Common;
using NyangoPress.Shared.Customers;
using NyangoPress.Shared.Orders;
using Xunit;

namespace NyangoPress.IntegrationTests.Orders;

public sealed class DesktopUpgradesIntegrationTests(NyangoPressApiFactory factory)
    : IClassFixture<NyangoPressApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<HttpClient> AuthorizedAsync(string role)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/demo-login", new DemoLoginRequest(role), JsonOpts);
        login.EnsureSuccessStatusCode();
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    [Fact]
    public async Task CreateGarmentWithStyleImage_AutoGeneratesPrices_AndReturnsImageUrl()
    {
        var manager = await AuthorizedAsync(Roles.Manager);
        var uniqueCode = $"KABA_{Guid.NewGuid():N}"[..12].ToUpperInvariant();

        var createResp = await manager.PostAsJsonAsync(
            "/api/catalog/garments",
            new UpsertCatalogGarmentRequest(
                uniqueCode,
                "Kaba Ngondo Cérémonie",
                "Ceremonial Kaba Dress",
                "Tenues",
                "Checkroom",
                true,
                "_content/NyangoPress.UI/garments/boubou.svg",
                3500m),
            JsonOpts);

        createResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var created = await createResp.Content.ReadFromJsonAsync<CatalogGarmentDto>(JsonOpts);
        created.Should().NotBeNull();
        created!.ImageUrl.Should().Be("_content/NyangoPress.UI/garments/boubou.svg");

        var catalogResp = await manager.GetAsync("/api/catalog?activeOnly=false");
        catalogResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var bundle = await catalogResp.Content.ReadFromJsonAsync<CatalogBundleDto>(JsonOpts);
        bundle!.Garments.Should().Contain(g => g.Code == uniqueCode && g.ImageUrl == "_content/NyangoPress.UI/garments/boubou.svg");
        bundle.Prices.Should().Contain(p => p.GarmentTypeId == created.Id && p.BasePrice > 0m);
    }

    [Fact]
    public async Task OrderDocuments_UniqueCodes_PdfExports_StorageWorkflow_And_ExpiringLiveTrackingLink()
    {
        var manager = await AuthorizedAsync(Roles.Manager);
        var anon = factory.CreateClient();

        // 1. Créer un client
        var custResp = await manager.PostAsJsonAsync(
            "/api/customers",
            new CreateCustomerRequest(
                CustomerType.Individual,
                "Client Test PDF & Rangement",
                $"+23769{Random.Shared.Next(1000000, 9999999)}",
                null,
                "test-pdf@nyangopress.cm",
                "Bastos, Yaoundé",
                null,
                PreferredLanguage.Fr,
                true,
                true,
                true,
                true,
                true),
            JsonOpts);
        custResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var customer = await custResp.Content.ReadFromJsonAsync<CustomerDto>(JsonOpts);

        // 2. Créer une commande -> doit porter des codes & libellés uniques + QR unique + TrackingToken
        var orderResp = await manager.PostAsJsonAsync(
            "/api/orders",
            new CreateOrderRequest(
                customer!.Id,
                DeliveryOption.StorePickup,
                null,
                null,
                false,
                null,
                5000m,
                null,
                true,
                "Test complet PDF + rangement + lien expirant",
                [
                    new CreateOrderItemRequest("SUIT", "DRY_CLEAN", false, false, "Bleu nuit", "Atelier", null, null, null)
                ]),
            JsonOpts);
        orderResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = await orderResp.Content.ReadFromJsonAsync<OrderDto>(JsonOpts);
        order.Should().NotBeNull();
        order!.TicketNumber.Should().StartWith("NP-");
        order.InvoiceNumber.Should().StartWith("FAC-");
        order.ReceiptNumber.Should().StartWith("REC-");
        order.DocumentLabel.Should().Contain(order.TicketNumber).And.Contain(order.InvoiceNumber);
        order.DocumentQrCode.Should().StartWith("NYP-DOC|");
        order.TrackingToken.Should().NotBeNullOrWhiteSpace();
        order.IsTrackingExpired.Should().BeFalse();

        // 3. Vérifier les 3 documents PDF formatés (Facture A4, Ticket 80mm, Étiquettes QR)
        foreach (var path in new[]
        {
            $"/api/orders/{order.Id}/invoice.pdf",
            $"/api/orders/{order.Id}/ticket.pdf",
            $"/api/orders/{order.Id}/tags.pdf"
        })
        {
            var pdfResp = await manager.GetAsync(path);
            pdfResp.StatusCode.Should().Be(HttpStatusCode.OK, $"PDF endpoint {path} should succeed");
            pdfResp.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
            var bytes = await pdfResp.Content.ReadAsByteArrayAsync();
            bytes.Length.Should().BeGreaterThan(500);
            Encoding.ASCII.GetString(bytes, 0, 5).Should().Be("%PDF-");
        }

        // 4. Vérifier que le lien de suivi en direct est actif avant livraison/retrait
        var trackApiActive = await anon.GetAsync($"/api/track/{order.TrackingToken}");
        trackApiActive.StatusCode.Should().Be(HttpStatusCode.OK);
        var trackHtmlActive = await anon.GetAsync($"/track/{order.TrackingToken}");
        trackHtmlActive.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await trackHtmlActive.Content.ReadAsStringAsync();
        html.Should().Contain("NyangoPress").And.Contain("leaflet");

        // 5. Rangement des vêtements : création en lot d'emplacements + file non rangée + auto-rangement + libération
        var aisle = $"Z{Random.Shared.Next(1, 9)}";
        var bulkResp = await manager.PostAsJsonAsync(
            "/api/storage/locations/bulk",
            new BulkCreateStorageLocationsRequest(aisle, "1", 1, 3),
            JsonOpts);
        bulkResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var createdLocs = await bulkResp.Content.ReadFromJsonAsync<List<StorageLocationDto>>(JsonOpts);
        createdLocs.Should().HaveCount(3);

        var itemId = order.Items[0].Id;
        var unassignedResp = await manager.GetAsync($"/api/storage/unassigned-items?search={Uri.EscapeDataString(order.TicketNumber)}");
        unassignedResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var unassigned = await unassignedResp.Content.ReadFromJsonAsync<List<UnassignedStorageItemDto>>(JsonOpts);
        unassigned.Should().Contain(u => u.ItemId == itemId);

        // Avancer l'article jusqu'en contrôle qualité puis le ranger automatiquement -> passe automatiquement Prêt !
        (await manager.PostAsJsonAsync($"/api/production/items/{itemId}/status", new AdvanceItemStatusRequest(ItemStatus.Sorted), JsonOpts)).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync($"/api/production/items/{itemId}/status", new AdvanceItemStatusRequest(ItemStatus.InTreatment, TreatmentSubStep.DryCleaning), JsonOpts)).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync($"/api/production/items/{itemId}/status", new AdvanceItemStatusRequest(ItemStatus.QualityCheck), JsonOpts)).EnsureSuccessStatusCode();

        var autoAssignResp = await manager.PostAsync($"/api/storage/items/{itemId}/auto-assign", null);
        autoAssignResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var assignedItem = await autoAssignResp.Content.ReadFromJsonAsync<OrderItemDto>(JsonOpts);
        assignedItem!.StorageLocationId.Should().NotBeNull();
        assignedItem.Status.Should().Be(ItemStatus.Ready);

        // Libérer puis réassigner sur un cintre libre du lot créé
        var releaseResp = await manager.PostAsync($"/api/storage/locations/{assignedItem.StorageLocationId}/release", null);
        releaseResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var assignSpecificResp = await manager.PostAsJsonAsync(
            $"/api/storage/items/{itemId}/assign",
            new AssignStorageRequest(createdLocs![0].Id),
            JsonOpts);
        assignSpecificResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 6. Valider le retrait complet de la commande -> le lien client DOIT expirer immédiatement (410 Gone)
        var refreshed = await manager.GetFromJsonAsync<OrderDto>($"/api/orders/{order.Id}", JsonOpts);
        var pickupResp = await manager.PostAsJsonAsync(
            $"/api/orders/{order.Id}/pickup",
            new PickupOrderRequest(refreshed!.BalanceFcfa, null, false, null, refreshed.RowVersion),
            JsonOpts);
        pickupResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var trackApiExpired = await anon.GetAsync($"/api/track/{order.TrackingToken}");
        trackApiExpired.StatusCode.Should().Be(HttpStatusCode.Gone);
        var expiredJson = await trackApiExpired.Content.ReadAsStringAsync();
        expiredJson.Should().Contain("\"expired\":true");
        expiredJson.Should().NotContain(customer.Phone);
    }
}
