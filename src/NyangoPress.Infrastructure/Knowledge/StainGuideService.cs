using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Knowledge;
using NyangoPress.Domain.Knowledge;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Knowledge;

/// <summary>Recherche insensible à la casse (ILIKE PostgreSQL) sur la tache, les mots-clés et le textile.</summary>
public sealed class StainGuideService(AppDbContext db) : IStainGuideService
{
    public async Task<IReadOnlyList<StainGuideDto>> SearchAsync(string? query, string? fabric, CancellationToken ct = default)
    {
        var q = db.Set<StainGuideEntry>().AsNoTracking().Where(e => e.IsActive);

        // Chaque mot saisi doit apparaître quelque part (tache, mots-clés ou textile).
        foreach (var word in (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
        {
            var pattern = $"%{Escape(word)}%";
            q = q.Where(e => EF.Functions.ILike(e.Stain, pattern)
                             || (e.Keywords != null && EF.Functions.ILike(e.Keywords, pattern))
                             || EF.Functions.ILike(e.Fabric, pattern));
        }

        if (!string.IsNullOrWhiteSpace(fabric))
        {
            var pattern = $"%{Escape(fabric.Trim())}%";
            q = q.Where(e => EF.Functions.ILike(e.Fabric, pattern) || e.Fabric == "Tous textiles");
        }

        var items = await q.OrderBy(e => e.Stain).ThenBy(e => e.Fabric).Take(50).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<StainGuideDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var e = await db.Set<StainGuideEntry>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null ? null : ToDto(e);
    }

    public async Task<StainGuideDto> SaveAsync(Guid? id, SaveStainGuideCommand c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        StainGuideEntry entry;
        if (id is { } existingId)
        {
            entry = await db.Set<StainGuideEntry>().FirstOrDefaultAsync(x => x.Id == existingId, ct)
                ?? throw new KeyNotFoundException("Fiche introuvable.");
        }
        else
        {
            entry = new StainGuideEntry { BranchId = Guid.Empty };
            db.Set<StainGuideEntry>().Add(entry);
        }

        entry.Stain = StockService.Required(c.Stain, 100, "tache");
        entry.Fabric = StockService.Required(c.Fabric, 100, "textile");
        entry.Steps = StockService.Required(c.Steps, 4000, "étapes");
        entry.Products = StockService.Clean(c.Products, 500);
        entry.Warning = StockService.Clean(c.Warning, 1000);
        entry.Keywords = StockService.Clean(c.Keywords, 500);
        entry.IsActive = c.IsActive;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("IX_stain_guide_entries", StringComparison.OrdinalIgnoreCase) == true)
        {
            throw new InvalidOperationException($"Une fiche « {entry.Stain} / {entry.Fabric} » existe déjà.", ex);
        }
        return ToDto(entry);
    }

    /// <summary>Neutralise les jokers de LIKE saisis par l'utilisateur.</summary>
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static StainGuideDto ToDto(StainGuideEntry e) => new(
        e.Id, e.Stain, e.Fabric,
        e.Steps.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        e.Products, e.Warning, e.Keywords);
}
