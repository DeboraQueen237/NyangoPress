using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Inventory;
using NyangoPress.Domain.Inventory;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Inventory;

/// <summary>
/// Inventaires physiques. À la validation, l'écart appliqué est calculé sur le stock ACTUEL
/// (compté − stock du moment) : si des consommations ont eu lieu pendant le comptage, le stock final
/// est bien égal à ce qui a été compté. L'écart affiché, lui, compare au stock figé au démarrage.
/// </summary>
public sealed class InventorySessionService(AppDbContext db, IOperatorContext operatorContext, ILogger<InventorySessionService> logger)
    : IInventorySessionService
{
    private const int MaxAttempts = 3;

    public async Task<IReadOnlyList<InventorySessionSummaryDto>> GetAsync(CancellationToken ct = default)
    {
        var rows = await db.Set<InventorySession>().AsNoTracking()
            .OrderByDescending(s => s.StartedAt)
            .Take(100)
            .Select(s => new { s.Id, s.Status, s.StartedAt, s.ClosedAt, Total = s.Lines.Count, Counted = s.Lines.Count(l => l.CountedQuantity != null) })
            .ToListAsync(ct);
        return rows.Select(r => new InventorySessionSummaryDto(r.Id, r.Status.ToString(), r.StartedAt, r.ClosedAt, r.Total, r.Counted)).ToList();
    }

    public async Task<InventorySessionDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var session = await db.Set<InventorySession>().AsNoTracking()
            .Include(s => s.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        return session is null ? null : ToDto(session);
    }

    public async Task<InventorySessionDto> StartAsync(string? notes, CancellationToken ct = default)
    {
        var userId = RequireOperator();
        if (await db.Set<InventorySession>().AnyAsync(s => s.Status == InventorySessionStatus.Open, ct))
            throw new InvalidOperationException("Un inventaire est déjà en cours : validez-le ou annulez-le d'abord.");

        var products = await db.Set<Product>().AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new { p.Id, p.QuantityOnHand })
            .ToListAsync(ct);
        if (products.Count == 0)
            throw new InvalidOperationException("Aucun produit actif à inventorier.");

        var session = new InventorySession
        {
            StartedByUserId = userId,
            Notes = StockService.Clean(notes, 1000),
            Lines = products.Select(p => new InventoryCountLine { ProductId = p.Id, ExpectedQuantity = p.QuantityOnHand }).ToList()
        };
        db.Set<InventorySession>().Add(session);
        await db.SaveChangesAsync(ct);

        return (await GetByIdAsync(session.Id, ct))!;
    }

    public async Task<InventorySessionDto> RecordCountsAsync(Guid sessionId, IReadOnlyList<CountInput> counts, CancellationToken ct = default)
    {
        var userId = RequireOperator();
        if (counts is null || counts.Count == 0)
            throw new ArgumentException("Indiquez au moins une quantité comptée.");
        if (counts.Any(c => c.CountedQuantity < 0))
            throw new ArgumentException("Une quantité comptée ne peut pas être négative.");

        var session = await OpenSessionAsync(sessionId, ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var count in counts)
        {
            var line = session.Lines.FirstOrDefault(l => l.ProductId == count.ProductId)
                ?? throw new ArgumentException("Un produit compté ne fait pas partie de cet inventaire.");
            line.CountedQuantity = count.CountedQuantity;
            line.CountedAt = now;
            line.CountedByUserId = userId;
        }
        await db.SaveChangesAsync(ct);

        return (await GetByIdAsync(sessionId, ct))!;
    }

    public async Task<InventorySessionDto> ValidateAsync(Guid sessionId, CancellationToken ct = default)
    {
        var userId = RequireOperator();

        for (var attempt = 1; ; attempt++)
        {
            var session = await OpenSessionAsync(sessionId, ct);
            var counted = session.Lines.Where(l => l.CountedQuantity != null).ToList();
            if (counted.Count == 0)
                throw new InvalidOperationException("Aucun produit compté : rien à valider.");

            var ids = counted.Select(l => l.ProductId).ToList();
            var products = await db.Set<Product>().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            var reason = $"Inventaire du {session.StartedAt:dd/MM/yyyy}";

            foreach (var line in counted)
            {
                var product = products[line.ProductId];
                var delta = line.CountedQuantity!.Value - product.QuantityOnHand;
                if (delta == 0) continue;
                db.Set<StockMovement>().Add(product.ApplyMovement(StockMovementType.InventoryCount, delta, userId, reason));
            }

            session.Status = InventorySessionStatus.Validated;
            session.ClosedAt = DateTimeOffset.UtcNow;
            session.ClosedByUserId = userId;

            try
            {
                await db.SaveChangesAsync(ct); // tous les ajustements ou aucun
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                logger.LogInformation("Stock modifié pendant la validation de l'inventaire {Id} : nouvelle tentative.", sessionId);
                db.ChangeTracker.Clear();
                continue;
            }

            logger.LogInformation("Inventaire {Id} validé : {Count} produit(s) compté(s).", sessionId, counted.Count);
            return (await GetByIdAsync(sessionId, ct))!;
        }
    }

    public async Task CancelAsync(Guid sessionId, CancellationToken ct = default)
    {
        var userId = RequireOperator();
        var session = await OpenSessionAsync(sessionId, ct);
        session.Status = InventorySessionStatus.Cancelled;
        session.ClosedAt = DateTimeOffset.UtcNow;
        session.ClosedByUserId = userId;
        await db.SaveChangesAsync(ct);
    }

    private async Task<InventorySession> OpenSessionAsync(Guid id, CancellationToken ct)
    {
        var session = await db.Set<InventorySession>().Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new KeyNotFoundException("Inventaire introuvable.");
        if (session.Status != InventorySessionStatus.Open)
            throw new InvalidOperationException("Cet inventaire est déjà clôturé.");
        return session;
    }

    private Guid RequireOperator()
        => operatorContext.UserId is { } id && id != Guid.Empty
            ? id
            : throw new InvalidOperationException("Utilisateur courant inconnu.");

    private static InventorySessionDto ToDto(InventorySession s)
    {
        var lines = s.Lines
            .OrderBy(l => l.Product.Name)
            .Select(l => new InventoryLineDto(l.ProductId, l.Product.Name, l.Product.Unit, l.ExpectedQuantity, l.CountedQuantity,
                l.Difference, (l.Difference ?? 0m) * l.Product.UnitCost))
            .ToList();

        return new InventorySessionDto(s.Id, s.Status.ToString(), s.StartedAt, s.ClosedAt, s.Notes, lines,
            lines.Count(l => l.CountedQuantity != null),
            lines.Count(l => l.Difference is { } d && d != 0),
            lines.Sum(l => l.DifferenceValue));
    }
}
