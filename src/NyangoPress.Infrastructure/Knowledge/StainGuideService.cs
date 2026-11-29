using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Knowledge;
using NyangoPress.Domain.Knowledge;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Knowledge;

/// <summary>Recherche insensible à la casse et aux accents sur la tache, les mots-clés et le textile.</summary>
public sealed class StainGuideService(AppDbContext db) : IStainGuideService
{
    public async Task<IReadOnlyList<StainGuideDto>> SearchAsync(string? query, string? fabric, CancellationToken ct = default)
    {
        var words = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(5).Select(Normalize).Where(word => word.Length > 0).ToArray();
        var fabricFilter = Normalize(fabric);

        // Keep matching provider-independent and accent-insensitive; the guide is a small reference catalogue.
        var entries = await db.Set<StainGuideEntry>()
            .AsNoTracking()
            .Where(e => e.IsActive)
            .OrderBy(e => e.Stain)
            .ThenBy(e => e.Fabric)
            .ToListAsync(ct);

        return entries
            .Where(e => words.All(word =>
                Normalize(e.Stain).Contains(word)
                || (e.Keywords is not null && Normalize(e.Keywords).Contains(word))
                || Normalize(e.Fabric).Contains(word)))
            .Where(e => string.IsNullOrWhiteSpace(fabric)
                        || Normalize(e.Fabric).Contains(fabricFilter)
                        || Normalize(e.Fabric) == "tous textiles")
            .Take(50)
            .Select(ToDto)
            .ToList();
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

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized
            .Where(ch => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch)
                         != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray();
        return new string(chars).Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
    }

    private static StainGuideDto ToDto(StainGuideEntry e) => new(
        e.Id, e.Stain, e.Fabric,
        e.Steps.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        e.Products, e.Warning, e.Keywords);
}
