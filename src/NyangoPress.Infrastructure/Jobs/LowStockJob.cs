using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Domain.Inventory;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Rappel quotidien (chaque matin) des produits toujours sous leur seuil.
/// L'alerte immédiate, elle, part depuis StockService dès qu'un mouvement fait passer un produit sous le seuil.
/// </summary>
public sealed class LowStockJob(AppDbContext db, IStockAlertNotifier alerts, JobClock clock, ILogger<LowStockJob> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 1)]
    public async Task RunAsync(CancellationToken ct)
    {
        var activeProducts = await db.Set<Product>().AsNoTracking()
            .Where(p => p.IsActive)
            .ToListAsync(ct);

        var products = activeProducts
            .Where(p => p.QuantityOnHand <= p.MinThreshold)
            .OrderBy(p => p.QuantityOnHand)
            .ToList();

        var occasion = clock.Today.ToString("yyyyMMdd");
        var sent = 0;
        foreach (var product in products)
            sent += await alerts.NotifyAsync(product, occasion, ct);

        if (products.Count > 0)
            logger.LogInformation("{Products} produit(s) sous le seuil, {Sent} alerte(s) mise(s) en file.", products.Count, sent);
    }
}
