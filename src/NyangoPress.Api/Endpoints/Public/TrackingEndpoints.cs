using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Api.Common;
using NyangoPress.Application.Delivery;
using NyangoPress.Domain.Delivery;
using NyangoPress.Domain.Orders;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Delivery;

namespace NyangoPress.Api.Endpoints.Public;

public static class TrackingEndpoints
{
    public static RouteGroupBuilder MapPublicTrackingEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/public")
            .WithTags("PublicPortal")
            .AllowAnonymous()
            .RequireRateLimiting("public");

        group.MapGet("/tracking/{ticketNumber}", async (
            string ticketNumber,
            [FromQuery] string code,
            IPublicTrackingService service,
            CancellationToken ct)
            => (await service.TrackOrderAsync(ticketNumber, code, ct)).ToHttpResult());

        group.MapGet("/zones", async (IPublicTrackingService service, CancellationToken ct)
            => Results.Ok(await service.GetPublicZonesAsync(ct)));

        group.MapPost("/pickup-requests", async (
            CreatePickupRequest request,
            IPublicTrackingService service,
            CancellationToken ct) =>
        {
            var res = await service.SubmitPickupRequestAsync(request, ct);
            return res.IsSuccess
                ? Results.Created($"/api/public/pickup-requests/{res.Value.Id}", res.Value)
                : res.ToHttpResult();
        });

        // API JSON temps réel pour le lien de suivi livraison expirant envoyé par notification au client
        app.MapGet("/api/track/{token}", async (string token, AppDbContext db, CancellationToken ct) =>
        {
            var order = await db.Set<Order>()
                .AsNoTracking()
                .Include(o => o.Customer)
                .Include(o => o.Items)
                .Include(o => o.DeliveryOrder)
                .FirstOrDefaultAsync(o => o.TrackingToken == token, ct);

            if (order is null)
                return Results.NotFound(new { expired = true, message = "Lien de suivi introuvable." });

            var now = DateTimeOffset.UtcNow;
            if (order.IsTrackingLinkExpired(now))
            {
                return Results.Json(new
                {
                    expired = true,
                    ticketNumber = order.TicketNumber,
                    status = order.Status.ToString(),
                    completedAt = order.PickedUpAt ?? order.DeliveryOrder?.CompletedAt ?? order.CancelledAt,
                    message = "Ce lien de suivi a expiré car votre commande a été effectuée et validée. Merci de votre confiance !"
                }, statusCode: StatusCodes.Status410Gone);
            }

            DriverLocation? latestLoc = null;
            if (order.DeliveryOrder is not null)
            {
                latestLoc = await db.Set<DriverLocation>()
                    .AsNoTracking()
                    .Where(l => l.DeliveryOrderId == order.DeliveryOrder.Id || (order.DeliveryOrder.DriverId != null && l.DriverId == order.DeliveryOrder.DriverId))
                    .OrderByDescending(l => l.RecordedAt)
                    .FirstOrDefaultAsync(ct);
            }

            return Results.Ok(new
            {
                expired = false,
                ticketNumber = order.TicketNumber,
                invoiceNumber = order.InvoiceNumber,
                status = order.Status.ToString(),
                deliveryStatus = order.DeliveryOrder?.Status.ToString(),
                promisedAt = order.PromisedAt,
                readyItemsCount = order.Items.Count(i => i.Status == ItemStatus.Ready || i.Status == ItemStatus.Delivered),
                itemsCount = order.Items.Count,
                driverName = order.DeliveryOrder?.DriverName,
                driverLatitude = latestLoc?.Latitude,
                driverLongitude = latestLoc?.Longitude,
                driverUpdatedAt = latestLoc?.RecordedAt,
                destinationLatitude = order.DeliveryOrder?.DestinationLatitude,
                destinationLongitude = order.DeliveryOrder?.DestinationLongitude,
                items = order.Items.Select(i => new
                {
                    i.GarmentName,
                    i.ServiceName,
                    status = i.Status.ToString()
                })
            });
        }).AllowAnonymous().RequireRateLimiting("public").WithTags("LiveDeliveryTracking");

        // Lien unique autonome envoyé au client par WhatsApp/SMS/Email pour suivre le livreur en direct sur la carte (expire dès validation)
        app.MapGet("/track/{token}", (string token) =>
        {
            var safeToken = JavaScriptEncoder.Default.Encode(token);
            var html = $$"""
<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width,initial-scale=1" />
<title>Suivi Livraison en Direct — NyangoPress</title>
<link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css" />
<style>
  body { margin:0; font-family: 'Segoe UI', system-ui, sans-serif; background:#090F1D; color:#F1F5F9; }
  .wrap { max-width:680px; margin:0 auto; padding:20px 16px 36px; }
  .head { background:linear-gradient(135deg,#14213D,#0D9488); border:1px solid rgba(245,193,86,.4); border-radius:18px; padding:18px 20px; margin-bottom:16px; }
  .brand { font-size:20px; font-weight:800; letter-spacing:-.3px; }
  .brand span { color:#5EEAD4; }
  .pill { display:inline-block; margin-top:6px; padding:4px 10px; border-radius:999px; background:rgba(245,193,86,.18); color:#F5C156; font-size:12px; font-weight:700; }
  .card { background:#111C31; border:1px solid #1E2F4D; border-radius:16px; padding:16px; margin-bottom:14px; }
  #map { height:310px; border-radius:14px; overflow:hidden; background:#0E1A30; }
  .expired { text-align:center; padding:34px 20px; border:1px solid rgba(34,197,94,.4); }
  .expired h2 { color:#4ADE80; margin:0 0 8px; }
  .item-row { display:flex; justify-content:space-between; padding:8px 0; border-bottom:1px solid #1E2F4D; font-size:14px; }
  .badge { padding:2px 9px; border-radius:999px; font-size:12px; background:#1E3158; color:#5EEAD4; font-weight:600; }
</style>
</head>
<body>
<div class="wrap">
  <div class="head">
    <div class="brand">Nyango<span>Press</span></div>
    <div style="font-size:13px;opacity:.9;margin-top:2px;">Suivi en direct de votre commande &amp; livreur</div>
    <div id="statusPill" class="pill">Chargement...</div>
  </div>
  <div id="content"></div>
</div>
<script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script>
<script>
const token = "{{safeToken}}";
let map, driverMarker, destMarker;

async function refresh() {
  const res = await fetch('/api/track/' + encodeURIComponent(token));
  const data = await res.json().catch(() => ({}));
  const el = document.getElementById('content');
  const pill = document.getElementById('statusPill');

  if (res.status === 410 || data.expired) {
    pill.textContent = 'Lien expiré · Commande clôturée';
    el.innerHTML = `<div class="card expired">
      <h2>✓ Commande effectuée et validée</h2>
      <p style="color:#CBD5E1;line-height:1.5;">${data.message || 'Ce lien de suivi temporaire a expiré automatiquement.'}</p>
      <p style="font-size:12px;color:#94A3B8;margin-top:12px;">Ticket : ${data.ticketNumber || '—'} · NyangoPress</p>
    </div>`;
    return;
  }
  if (!res.ok) {
    pill.textContent = 'Introuvable';
    el.innerHTML = `<div class="card">Lien de suivi invalide ou inexistant.</div>`;
    return;
  }

  pill.textContent = `Ticket ${data.ticketNumber} · ${data.deliveryStatus || data.status}`;
  if (!document.getElementById('map')) {
    el.innerHTML = `
      <div class="card">
        <div style="display:flex;justify-content:space-between;margin-bottom:10px;font-size:14px;">
          <div><b>Livreur :</b> ${data.driverName || 'Assignation en cours'}</div>
          <div><b>Articles prêts :</b> ${data.readyItemsCount}/${data.itemsCount}</div>
        </div>
        <div id="map"></div>
        <div id="gpsMeta" style="font-size:12px;color:#94A3B8;margin-top:8px;">Actualisation automatique toutes les 5 secondes · Ce lien expirera automatiquement dès la validation de livraison.</div>
      </div>
      <div class="card" id="itemsCard"></div>`;
  }

  const itemsHtml = (data.items || []).map(i =>
    `<div class="item-row"><div><b>${i.garmentName}</b> <span style="opacity:.7">· ${i.serviceName}</span></div><span class="badge">${i.status}</span></div>`
  ).join('');
  document.getElementById('itemsCard').innerHTML = `<div style="font-weight:700;margin-bottom:6px;color:#F5C156;">Détail de vos vêtements</div>` + itemsHtml;

  const lat = data.driverLatitude || data.destinationLatitude || 4.0511;
  const lng = data.driverLongitude || data.destinationLongitude || 9.7679;
  if (typeof L !== 'undefined') {
    if (!map) {
      map = L.map('map').setView([lat, lng], 14);
      L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', { attribution: '&copy; OpenStreetMap' }).addTo(map);
    }
    if (data.driverLatitude && data.driverLongitude) {
      if (!driverMarker) driverMarker = L.marker([data.driverLatitude, data.driverLongitude]).addTo(map).bindPopup('Livreur NyangoPress').openPopup();
      else driverMarker.setLatLng([data.driverLatitude, data.driverLongitude]);
      map.panTo([data.driverLatitude, data.driverLongitude]);
    }
    if (data.destinationLatitude && data.destinationLongitude && !destMarker) {
      destMarker = L.circleMarker([data.destinationLatitude, data.destinationLongitude], { radius:9, color:'#14213D', fillColor:'#F5C156', fillOpacity:0.95 }).addTo(map).bindPopup('Destination livraison');
    }
  } else {
    document.getElementById('map').innerHTML = `<div style="height:100%;display:flex;align-items:center;justify-content:center;flex-direction:column;">
      <div style="font-weight:700;color:#5EEAD4;">Position GPS Livreur</div>
      <div>${lat.toFixed(5)}, ${lng.toFixed(5)}</div></div>`;
  }
}

refresh();
setInterval(refresh, 5000);
</script>
</body>
</html>
""";
            return Results.Content(html, "text/html; charset=utf-8");
        }).AllowAnonymous().RequireRateLimiting("public").WithTags("LiveDeliveryTracking");

        return group;
    }
}
