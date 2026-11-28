using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Inventory;
using NyangoPress.Application.Notifications;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Notifications;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Suppliers;

/// <summary>
/// Bons de commande fournisseurs (J3).
/// Cycle : Draft → Sent → PartiallyReceived → Received ; Cancelled possible tant que rien n'est reçu.
/// La réception met le stock à jour par des mouvements PurchaseReceipt, dans la même transaction.
/// Le PDF sera ajouté quand IDocumentService (Dev 3) sera disponible ; en attendant, le détail
/// des lignes est écrit dans le message envoyé au fournisseur.
/// </summary>
public sealed class PurchaseOrderService(
    AppDbContext db,
    INotificationService notifications,
    IOperatorContext operatorContext,
    ILogger<PurchaseOrderService> logger) : IPurchaseOrderService
{
    private const int MaxAttempts = 3;
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    // ---------- Lecture ----------

    public async Task<IReadOnlyList<PurchaseOrderDto>> GetAsync(PurchaseOrderStatus? status = null, CancellationToken ct = default)
    {
        var query = db.Set<PurchaseOrder>().AsNoTracking().Include(o => o.Supplier).Include(o => o.Lines).AsQueryable();
        if (status is not null)
            query = query.Where(o => o.Status == status);

        var orders = await query.OrderByDescending(o => o.CreatedAt).Take(500).ToListAsync(ct);
        var names = await ProductNamesAsync(orders.SelectMany(o => o.Lines).Select(l => l.ProductId), ct);
        return orders.Select(o => ToDto(o, names)).ToList();
    }

    public async Task<PurchaseOrderDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var order = await db.Set<PurchaseOrder>().AsNoTracking()
            .Include(o => o.Supplier).Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return null;

        var names = await ProductNamesAsync(order.Lines.Select(l => l.ProductId), ct);
        return ToDto(order, names);
    }

    // ---------- Création ----------

    public async Task<PurchaseOrderDto> CreateDraftAsync(CreatePurchaseOrderCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Lines is null || command.Lines.Count == 0)
            throw new ArgumentException("Un bon de commande doit contenir au moins une ligne.");
        if (command.Lines.GroupBy(l => l.ProductId).Any(g => g.Count() > 1))
            throw new ArgumentException("Un même produit apparaît sur plusieurs lignes : regroupez les quantités.");
        foreach (var line in command.Lines)
        {
            if (line.Quantity <= 0) throw new ArgumentException("Chaque ligne doit avoir une quantité positive.");
            StockService.EnsureNotNegative(line.UnitPrice, "prix unitaire");
        }

        var supplier = await db.Set<Supplier>().FirstOrDefaultAsync(s => s.Id == command.SupplierId, ct)
            ?? throw new KeyNotFoundException("Fournisseur introuvable.");
        if (!supplier.IsActive)
            throw new InvalidOperationException($"Le fournisseur {supplier.Name} est désactivé.");

        var productIds = command.Lines.Select(l => l.ProductId).ToList();
        var found = await db.Set<Product>().Where(p => productIds.Contains(p.Id) && p.IsActive).CountAsync(ct);
        if (found != productIds.Count)
            throw new KeyNotFoundException("Un ou plusieurs produits sont introuvables ou désactivés.");

        var notes = StockService.Clean(command.Notes, 1000);

        for (var attempt = 1; ; attempt++)
        {
            var order = new PurchaseOrder
            {
                Number = await NextNumberAsync(ct),
                SupplierId = supplier.Id,
                Status = PurchaseOrderStatus.Draft,
                ExpectedDate = command.ExpectedDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(supplier.LeadTimeDays)),
                Notes = notes,
                Lines = command.Lines.Select(l => new PurchaseOrderLine
                {
                    ProductId = l.ProductId,
                    QuantityOrdered = l.Quantity,
                    UnitPrice = l.UnitPrice
                }).ToList()
            };
            db.Set<PurchaseOrder>().Add(order);

            try
            {
                await db.SaveChangesAsync(ct);
                return (await GetByIdAsync(order.Id, ct))!;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts && IsNumberConflict(ex))
            {
                // Deux bons créés au même moment ont reçu le même numéro : on en prend un autre.
                logger.LogInformation("Numéro {Number} déjà pris, nouvelle tentative.", order.Number);
                db.Entry(order).State = EntityState.Detached;
                foreach (var line in order.Lines) db.Entry(line).State = EntityState.Detached;
            }
        }
    }

    /// <summary>Format BC-2026-0001, remis à zéro chaque année.</summary>
    private async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var prefix = $"BC-{DateTime.UtcNow.Year}-";
        var last = await db.Set<PurchaseOrder>().IgnoreQueryFilters()
            .Where(o => o.Number.StartsWith(prefix))
            .OrderByDescending(o => o.Number)
            .Select(o => o.Number)
            .FirstOrDefaultAsync(ct);

        var next = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{next:D4}";
    }

    private static bool IsNumberConflict(DbUpdateException ex)
        => ex.InnerException?.Message.Contains("IX_purchase_orders_Number", StringComparison.OrdinalIgnoreCase) == true;

    // ---------- Envoi ----------

    public async Task SendToSupplierAsync(Guid purchaseOrderId, CancellationToken ct = default)
    {
        var order = await db.Set<PurchaseOrder>()
            .Include(o => o.Supplier).Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == purchaseOrderId, ct)
            ?? throw new KeyNotFoundException("Bon de commande introuvable.");

        if (order.Status != PurchaseOrderStatus.Draft)
            throw new InvalidOperationException($"Seul un brouillon peut être envoyé (statut actuel : {order.Status}).");

        var supplier = order.Supplier;
        var phone = supplier.WhatsApp ?? supplier.Phone;
        // Un seul canal, par ordre de préférence : e-mail, puis WhatsApp, puis SMS.
        var channel =
            !string.IsNullOrWhiteSpace(supplier.Email) ? NotificationChannel.Email
            : !string.IsNullOrWhiteSpace(supplier.WhatsApp) ? NotificationChannel.WhatsApp
            : !string.IsNullOrWhiteSpace(supplier.Phone) ? NotificationChannel.Sms
            : throw new InvalidOperationException($"Le fournisseur {supplier.Name} n'a ni e-mail ni téléphone.");
        var channels = new[] { channel };

        var names = await ProductNamesAsync(order.Lines.Select(l => l.ProductId), ct);
        var linesText = string.Join("\n", order.Lines.Select(l =>
            $"- {names.GetValueOrDefault(l.ProductId, "?")} : {l.QuantityOrdered.ToString("0.###", Fr)} × {Money(l.UnitPrice)}"));

        order.Status = PurchaseOrderStatus.Sent;
        order.SentAt = DateTimeOffset.UtcNow;

        // Le service de notifications enregistre aussi ce changement de statut (même DbContext).
        var receipt = await notifications.SendAsync(new NotificationRequest
        {
            TemplateKey = NotificationTemplateKeys.PurchaseOrderSent,
            Recipient = new NotificationRecipient
            {
                Name = supplier.ContactName ?? supplier.Name,
                Email = supplier.Email,
                Phone = phone,
                Language = "fr"
            },
            Variables = new Dictionary<string, string>
            {
                ["SupplierName"] = supplier.ContactName ?? supplier.Name,
                ["PurchaseOrderNumber"] = order.Number,
                ["Lines"] = linesText,
                ["Total"] = Money(order.Total),
                ["ExpectedDate"] = order.ExpectedDate?.ToString("dd/MM/yyyy", Fr) ?? "dès que possible"
            },
            Channels = channels,
            Priority = NotificationPriority.Normal,
            CorrelationId = $"purchase-order:{order.Id}:sent"
        }, ct);

        if (!receipt.Queued)
            throw new InvalidOperationException("Le message au fournisseur n'a pas pu être mis en file. Vérifiez ses coordonnées.");

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Bon de commande {Number} envoyé à {Supplier} ({Channels}).", order.Number, supplier.Name, string.Join(", ", channels));
    }

    // ---------- Réception ----------

    public async Task<PurchaseOrderDto> ReceiveAsync(ReceivePurchaseOrderCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Lines is null || command.Lines.Count == 0)
            throw new ArgumentException("Indiquez au moins une ligne reçue.");
        if (command.Lines.Any(l => l.QuantityReceived <= 0))
            throw new ArgumentException("Chaque quantité reçue doit être positive.");
        if (command.Lines.GroupBy(l => l.ProductId).Any(g => g.Count() > 1))
            throw new ArgumentException("Un même produit apparaît plusieurs fois dans la réception.");

        var userId = operatorContext.UserId is { } id && id != Guid.Empty
            ? id
            : throw new InvalidOperationException("Utilisateur courant inconnu : impossible de tracer la réception.");

        for (var attempt = 1; ; attempt++)
        {
            var order = await db.Set<PurchaseOrder>().Include(o => o.Lines)
                .FirstOrDefaultAsync(o => o.Id == command.PurchaseOrderId, ct)
                ?? throw new KeyNotFoundException("Bon de commande introuvable.");

            if (order.Status is not (PurchaseOrderStatus.Sent or PurchaseOrderStatus.PartiallyReceived))
                throw new InvalidOperationException($"Ce bon ne peut pas être réceptionné (statut : {order.Status}).");

            var productIds = command.Lines.Select(l => l.ProductId).ToList();
            var products = await db.Set<Product>().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

            foreach (var input in command.Lines)
            {
                var line = order.Lines.FirstOrDefault(l => l.ProductId == input.ProductId)
                    ?? throw new ArgumentException("Un produit reçu ne figure pas sur ce bon de commande.");
                var product = products.GetValueOrDefault(input.ProductId)
                    ?? throw new KeyNotFoundException("Produit introuvable.");

                var remaining = line.QuantityOrdered - line.QuantityReceived;
                if (input.QuantityReceived > remaining)
                    throw new InvalidOperationException(
                        $"{product.Name} : {input.QuantityReceived} reçu(s) mais seulement {remaining} restant(s) à recevoir.");

                line.QuantityReceived += input.QuantityReceived;
                var movement = product.ApplyMovement(StockMovementType.PurchaseReceipt, input.QuantityReceived, userId,
                    $"Réception {order.Number}", order.Id);
                db.Set<StockMovement>().Add(movement);
            }

            order.Status = order.IsFullyReceived ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;

            try
            {
                await db.SaveChangesAsync(ct); // bon + lignes + stocks + mouvements : tout ou rien
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                logger.LogInformation("Stock modifié pendant la réception de {Number} : nouvelle tentative.", order.Number);
                db.ChangeTracker.Clear();
                continue;
            }

            return (await GetByIdAsync(order.Id, ct))!;
        }
    }

    // ---------- Annulation ----------

    public async Task CancelAsync(Guid purchaseOrderId, string reason, CancellationToken ct = default)
    {
        var cleanReason = StockService.Required(reason, 300, "motif d'annulation");
        var order = await db.Set<PurchaseOrder>().Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == purchaseOrderId, ct)
            ?? throw new KeyNotFoundException("Bon de commande introuvable.");

        if (order.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Sent) || order.Lines.Any(l => l.QuantityReceived > 0))
            throw new InvalidOperationException("Impossible d'annuler un bon déjà (partiellement) reçu ou déjà annulé.");

        order.Status = PurchaseOrderStatus.Cancelled;
        var note = $"Annulé le {DateTime.UtcNow:dd/MM/yyyy} : {cleanReason}";
        order.Notes = string.IsNullOrEmpty(order.Notes) ? note : $"{order.Notes}\n{note}";
        if (order.Notes.Length > 1000) order.Notes = order.Notes[^1000..];

        await db.SaveChangesAsync(ct);
    }

    // ---------- Outils ----------

    private async Task<Dictionary<Guid, string>> ProductNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new Dictionary<Guid, string>();
        return await db.Set<Product>().IgnoreQueryFilters().AsNoTracking()
            .Where(p => list.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);
    }

    private static PurchaseOrderDto ToDto(PurchaseOrder o, IReadOnlyDictionary<Guid, string> names) => new(
        o.Id, o.Number, o.SupplierId, o.Supplier.Name, o.Status, o.ExpectedDate, o.Total,
        o.Lines.Select(l => new PurchaseOrderLineDto(l.ProductId, names.GetValueOrDefault(l.ProductId, "?"),
            l.QuantityOrdered, l.QuantityReceived, l.UnitPrice)).ToList());

    private static string Money(decimal amount) => $"{amount.ToString("N0", Fr)} FCFA";
}
