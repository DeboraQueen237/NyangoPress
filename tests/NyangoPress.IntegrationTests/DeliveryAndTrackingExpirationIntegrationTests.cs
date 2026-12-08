using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Delivery;
using NyangoPress.Application.Orders;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Customers;
using NyangoPress.Shared.Delivery;
using NyangoPress.Shared.Orders;

namespace NyangoPress.IntegrationTests;

public sealed class DeliveryAndTrackingExpirationIntegrationTests : IClassFixture<DesktopHostTestFixture>
{
    private readonly DesktopHostTestFixture _fx;

    public DeliveryAndTrackingExpirationIntegrationTests(DesktopHostTestFixture fx) => _fx = fx;

    [Fact]
    public async Task HomeDelivery_GpsBroadcast_SendsOpenStreetMapLink_AndOtpCompletionExpiresTracking()
    {
        var zones = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IDeliveryService>().GetZonesAsync(activeOnly: true));
        zones.Should().NotBeEmpty();
        var zone = zones[0];

        var customer = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<ICustomerService>().CreateAsync(new CreateCustomerRequest(
                CustomerType.Individual,
                "Pauline Livraison GPS",
                $"+23767{Random.Shared.Next(1000000, 9999999)}",
                null,
                "pauline.gps@nyangopress.cm",
                "Akwa, Douala",
                null,
                PreferredLanguage.Fr,
                true, true, true, true, true)));

        var orderRes = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IOrderService>().CreateAsync(new CreateOrderRequest(
                customer.Value!.Id,
                DeliveryOption.HomeDelivery,
                zone.Id,
                "Rue Joss, Akwa, Douala",
                false,
                null,
                5000m,
                null,
                true,
                null,
                [new CreateOrderItemRequest("DRESS", "DRY_CLEAN", false, false, "Rouge", null, null, null, null)])));

        orderRes.IsSuccess.Should().BeTrue();
        var order = orderRes.Value!;

        var deliveries = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IDeliveryService>().GetDeliveriesAsync());
        var delivery = deliveries.First(d => d.OrderId == order.Id);
        delivery.OtpCodeForStaffPreview.Should().NotBeNullOrWhiteSpace();

        // Affectation livreur + diffusion GPS + passage EnRoute
        var driverId = Guid.CreateVersion7();
        var assigned = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IDeliveryService>().AssignDriverAsync(delivery.Id, new AssignDeliveryRequest(driverId, "Moussa Express")));
        assigned.IsSuccess.Should().BeTrue();

        var gps = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IDeliveryService>().BroadcastLocationAsync(new BroadcastLocationRequest(delivery.Id, 4.05234, 9.70123, 8)));
        gps.IsSuccess.Should().BeTrue();

        var enRoute = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IDeliveryService>().UpdateStatusAsync(delivery.Id, new UpdateDeliveryStatusRequest(DeliveryStatus.EnRoute)));
        enRoute.IsSuccess.Should().BeTrue();

        // Vérifier que l'outbox contient bien le lien direct OpenStreetMap (zéro localhost web)
        var outboxMessages = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<AppDbContext>().Set<NotificationMessage>().AsNoTracking()
                .Where(m => m.CustomerId == customer.Value!.Id)
                .ToListAsync());

        outboxMessages.Should().NotBeEmpty();
        outboxMessages.Any(m => m.Body.Contains("openstreetmap.org", StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
        outboxMessages.Any(m => m.Body.Contains("localhost:5059", StringComparison.OrdinalIgnoreCase)).Should().BeFalse();

        // Validation finale par OTP => lien de suivi expiré automatiquement
        var completed = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<IDeliveryService>().CompleteDeliveryAsync(
                delivery.Id,
                new CompleteDeliveryRequest(delivery.OtpCodeForStaffPreview, null, null)));
        completed.IsSuccess.Should().BeTrue();
        completed.Value!.Status.Should().Be(DeliveryStatus.Delivered);

        var updatedOrder = await _fx.ExecuteAsync(sp => sp.GetRequiredService<IOrderService>().GetByIdAsync(order.Id));
        updatedOrder.Value!.IsTrackingExpired.Should().BeTrue();
    }
}
