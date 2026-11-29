using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NyangoPress.Domain.Knowledge;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Knowledge;

/// <summary>Insère les fiches de détachage de départ si la table est vide (une seule fois).</summary>
public sealed class KnowledgeStartup(IServiceScopeFactory scopes, ILogger<KnowledgeStartup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (await db.Set<StainGuideEntry>().IgnoreQueryFilters().AnyAsync(ct)) return;

            var entries = StainGuideSeed.All().ToList();
            db.Set<StainGuideEntry>().AddRange(entries);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("{Count} fiche(s) de détachage ajoutée(s).", entries.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Base pas encore migrée (ou indisponible) : on réessaiera au prochain démarrage.
            logger.LogWarning(ex, "Fiches de détachage non insérées.");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
