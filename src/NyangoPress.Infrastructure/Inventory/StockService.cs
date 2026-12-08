using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Inventory;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Inventory;

/// <summary>
/// Implémentation réelle des stocks (J3).
/// Règles : le stock ne devient jamais négatif (domaine + contrainte SQL), chaque mouvement a un auteur,
/// deux sorties simultanées sur le même produit ne peuvent pas « passer » toutes les deux (verrou optimiste xmin).
/// Erreurs levées : KeyNotFoundException (introuvable), ArgumentException (saisie invalide),
/// InvalidOperationException (règle métier : stock insuffisant, SKU déjà pris...).
/// </summary>
public sealed class StockService(AppDbContext db, IOperatorContext operatorContext, IStockAlertNotifier alerts, ILogger<StockService> logger)
    : IStockService, IProductService
{
    /// <summary>Si quelqu'un a modifié le même produit entre-temps, on recharge et on réessaie (2 fois max).</summary>
    private const int MaxConcurrencyAttempts = 3;

    private static readonly Expression<Func<Product, ProductStockDto>> ToDto = p => new ProductStockDto(
        p.Id, p.Name, p.Sku, p.Unit, p.QuantityOnHand, p.MinThreshold, p.UnitCost,
        p.QuantityOnHand <= p.MinThreshold,
        p.QuantityOnHand <= 0);

    // ---------- Lecture ----------

    public async Task<IReadOnlyList<ProductStockDto>> GetProductsAsync(bool onlyBelowThreshold = false, CancellationToken ct = default)
    {
        var query = db.Set<Product>().AsNoTracking().Where(p => p.IsActive);
        if (onlyBelowThreshold)
            query = query.Where(p => p.QuantityOnHand <= p.MinThreshold);

        return await query.OrderBy(p => p.Name).Select(ToDto).ToListAsync(ct);
    }

    public async Task<ProductStockDto?> GetProductAsync(Guid productId, CancellationToken ct = default)
        => await db.Set<Product>().AsNoTracking().Where(p => p.Id == productId).Select(ToDto).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<StockMovementDto>> GetMovementsAsync(Guid productId, DateOnly? from = null, DateOnly? to = null,
        CancellationToken ct = default)
    {
        var query = db.Set<StockMovement>().AsNoTracking().Where(m => m.ProductId == productId);

        if (from is { } f)
        {
            var start = new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(m => m.OccurredAt >= start);
        }
        if (to is { } t)
        {
            var endExclusive = new DateTimeOffset(t.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(m => m.OccurredAt < endExclusive);
        }

        return await query
            .OrderByDescending(m => m.OccurredAt)
            .Select(m => new StockMovementDto(m.Id, m.ProductId, m.Product.Name, m.Type, m.Quantity, m.QuantityAfter,
                m.PerformedByUserId, m.Reason, m.OccurredAt))
            .ToListAsync(ct);
    }

    public async Task<decimal> GetStockValueAsync(CancellationToken ct = default)
        => await db.Set<Product>().Where(p => p.IsActive).SumAsync(p => p.QuantityOnHand * p.UnitCost, ct);

    // ---------- Mouvements ----------

    public async Task<StockMovementDto> RecordMovementAsync(RecordStockMovementCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var userId = RequireOperator();
        var delta = SignedQuantity(command.Type, command.Quantity);
        var reason = Clean(command.Reason, 500);

        for (var attempt = 1; ; attempt++)
        {
            var product = await db.Set<Product>().FirstOrDefaultAsync(p => p.Id == command.ProductId, ct)
                ?? throw new KeyNotFoundException("Produit introuvable.");
            if (!product.IsActive)
                throw new InvalidOperationException($"Le produit {product.Name} est désactivé.");

            var wasBelow = product.IsBelowThreshold;
            var wasOut = product.QuantityOnHand <= 0;
            var movement = product.ApplyMovement(command.Type, delta, userId, reason);
            var versionProp = db.Entry(product).Property<uint>("Version");
            versionProp.CurrentValue = versionProp.OriginalValue + 1u;
            db.Set<StockMovement>().Add(movement);

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyAttempts)
            {
                logger.LogInformation("Produit {ProductId} modifié en même temps : nouvelle tentative ({Attempt}).", product.Id, attempt);
                db.ChangeTracker.Clear();
                continue;
            }

            var nowOut = product.QuantityOnHand <= 0;
            if ((!wasBelow && product.IsBelowThreshold) || (!wasOut && nowOut))
                await AlertManagersAsync(product, movement.Id, ct);

            return new StockMovementDto(movement.Id, product.Id, product.Name, movement.Type, movement.Quantity,
                movement.QuantityAfter, movement.PerformedByUserId, movement.Reason, movement.OccurredAt);
        }
    }

    /// <summary>
    /// Le signe dépend du type, pour éviter les erreurs de saisie :
    /// entrée = toujours +, consommation/perte = toujours −, ajustement/inventaire = signe saisi.
    /// Les réceptions passent obligatoirement par un bon de commande.
    /// </summary>
    public static decimal SignedQuantity(StockMovementType type, decimal quantity)
    {
        if (quantity == 0)
            throw new ArgumentException("La quantité ne peut pas être nulle.", nameof(quantity));

        return type switch
        {
            StockMovementType.Entry => Math.Abs(quantity),
            StockMovementType.Consumption or StockMovementType.Loss => -Math.Abs(quantity),
            StockMovementType.Adjustment or StockMovementType.InventoryCount => quantity,
            StockMovementType.PurchaseReceipt => throw new ArgumentException(
                "Une réception se fait depuis le bon de commande (POST /api/purchase-orders/{id}/receive).", nameof(type)),
            _ => throw new ArgumentException("Type de mouvement inconnu.", nameof(type))
        };
    }

    /// <summary>Le mouvement est déjà enregistré : un souci d'alerte ne doit pas le faire échouer.</summary>
    private async Task AlertManagersAsync(Product product, Guid movementId, CancellationToken ct)
    {
        try
        {
            await alerts.NotifyAsync(product, movementId.ToString("N"), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Alerte stock non envoyée pour {Product} (le rappel du matin la renverra).", product.Name);
        }
    }

    // ---------- Catalogue ----------

    public async Task<ProductStockDto> CreateAsync(CreateProductCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var name = Required(command.Name, 150, "nom");
        var sku = Required(command.Sku, 50, "référence (SKU)").ToUpperInvariant();
        var unit = Required(command.Unit, 20, "unité");
        EnsureNotNegative(command.MinThreshold, "seuil d'alerte");
        EnsureNotNegative(command.ReorderQuantity, "quantité de réapprovisionnement");
        EnsureNotNegative(command.UnitCost, "coût unitaire");
        EnsureNotNegative(command.InitialQuantity, "stock initial");

        if (await db.Set<Product>().IgnoreQueryFilters().AnyAsync(p => p.Sku == sku, ct))
            throw new InvalidOperationException($"La référence {sku} existe déjà.");
        await EnsureSupplierExistsAsync(command.DefaultSupplierId, ct);

        var product = new Product
        {
            Name = name,
            Sku = sku,
            Unit = unit,
            MinThreshold = command.MinThreshold,
            ReorderQuantity = command.ReorderQuantity,
            UnitCost = command.UnitCost,
            DefaultSupplierId = command.DefaultSupplierId,
            IsActive = true
        };
        db.Set<Product>().Add(product);

        if (command.InitialQuantity > 0)
        {
            var movement = product.ApplyMovement(StockMovementType.Entry, command.InitialQuantity, RequireOperator(), "Stock initial");
            db.Set<StockMovement>().Add(movement);
        }

        await SaveCatalogChangesAsync(sku, ct);
        return (await GetProductAsync(product.Id, ct))!;
    }

    public async Task<ProductStockDto> UpdateAsync(Guid productId, UpdateProductCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var product = await db.Set<Product>().FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new KeyNotFoundException("Produit introuvable.");

        EnsureNotNegative(command.MinThreshold, "seuil d'alerte");
        EnsureNotNegative(command.ReorderQuantity, "quantité de réapprovisionnement");
        EnsureNotNegative(command.UnitCost, "coût unitaire");
        await EnsureSupplierExistsAsync(command.DefaultSupplierId, ct);

        product.Name = Required(command.Name, 150, "nom");
        product.Unit = Required(command.Unit, 20, "unité");
        product.MinThreshold = command.MinThreshold;
        product.ReorderQuantity = command.ReorderQuantity;
        product.UnitCost = command.UnitCost;
        product.DefaultSupplierId = command.DefaultSupplierId;
        product.IsActive = command.IsActive;

        await SaveCatalogChangesAsync(product.Sku, ct);
        return (await GetProductAsync(product.Id, ct))!;
    }

    public async Task DeactivateAsync(Guid productId, CancellationToken ct = default)
    {
        var product = await db.Set<Product>().FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new KeyNotFoundException("Produit introuvable.");
        product.IsActive = false;
        await SaveCatalogChangesAsync(product.Sku, ct);
    }

    // ---------- Outils ----------

    private Guid RequireOperator()
        => operatorContext.UserId is { } id && id != Guid.Empty
            ? id
            : throw new InvalidOperationException("Utilisateur courant inconnu : impossible de tracer l'auteur du mouvement.");

    private async Task EnsureSupplierExistsAsync(Guid? supplierId, CancellationToken ct)
    {
        if (supplierId is { } id && !await db.Set<Supplier>().AnyAsync(s => s.Id == id, ct))
            throw new KeyNotFoundException("Fournisseur par défaut introuvable.");
    }

    private async Task SaveCatalogChangesAsync(string sku, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new InvalidOperationException("Ce produit vient d'être modifié par quelqu'un d'autre. Rechargez puis réessayez.", ex);
        }
        catch (DbUpdateException ex) when (IsSkuConflict(ex))
        {
            // Deux créations simultanées avec la même référence : l'index unique tranche.
            throw new InvalidOperationException($"La référence {sku} existe déjà.", ex);
        }
    }

    private static bool IsSkuConflict(DbUpdateException exception)
    {
        var message = exception.InnerException?.Message ?? exception.Message;
        return message.Contains("IX_products_Sku", StringComparison.OrdinalIgnoreCase)
               || message.Contains("products.Sku", StringComparison.OrdinalIgnoreCase);
    }

    public static string Required(string? value, int maxLength, string label)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v))
            throw new ArgumentException($"Le champ « {label} » est obligatoire.");
        if (v.Length > maxLength)
            throw new ArgumentException($"Le champ « {label} » dépasse {maxLength} caractères.");
        return v;
    }

    public static string? Clean(string? value, int maxLength)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        return v.Length <= maxLength ? v : throw new ArgumentException($"Texte trop long ({maxLength} caractères maximum).");
    }

    public static void EnsureNotNegative(decimal value, string label)
    {
        if (value < 0)
            throw new ArgumentException($"Le champ « {label} » ne peut pas être négatif.");
    }
}
