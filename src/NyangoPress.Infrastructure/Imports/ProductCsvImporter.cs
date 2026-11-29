using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Imports;
using NyangoPress.Application.Inventory;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Imports;

/// <summary>
/// Import du catalogue de produits depuis un CSV (reprise des données, J6).
/// Colonnes : Nom ; Reference ; Unite ; Seuil ; QuantiteReappro ; CoutUnitaire ; StockInitial ; Fournisseur
/// (Nom, Reference et Unite obligatoires ; Fournisseur = nom exact d'un fournisseur existant).
/// Tout ou rien : s'il y a une seule erreur, rien n'est importé (le rapport liste toutes les erreurs).
/// </summary>
public sealed class ProductCsvImporter(AppDbContext db, IProductService products) : IProductImportService
{
    public static readonly string[] RequiredColumns = ["Nom", "Reference", "Unite"];
    public const string TemplateHeader = "Nom;Reference;Unite;Seuil;QuantiteReappro;CoutUnitaire;StockInitial;Fournisseur";

    public async Task<ImportReport> ImportAsync(string csv, bool dryRun, CancellationToken ct = default)
    {
        var table = CsvTable.Parse(csv);
        var errors = new List<ImportRowError>();

        foreach (var column in RequiredColumns.Where(c => !table.HasColumn(c)))
            errors.Add(new ImportRowError(1, column, $"Colonne obligatoire manquante : {column}."));
        if (errors.Count > 0)
            return new ImportReport(dryRun, table.Rows.Count, 0, errors);

        var existingSkus = (await db.Set<Product>().IgnoreQueryFilters().Select(p => p.Sku).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var suppliers = (await db.Set<Supplier>().AsNoTracking().Where(s => s.IsActive).Select(s => new { s.Id, s.Name }).ToListAsync(ct))
            .GroupBy(s => CsvTable.Normalize(s.Name)).ToDictionary(g => g.Key, g => g.First().Id);

        var commands = new List<CreateProductCommand>();
        var skusInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (line, row) in table.Rows)
        {
            var name = table.Get(row, "Nom");
            var sku = table.Get(row, "Reference")?.ToUpperInvariant();
            var unit = table.Get(row, "Unite");
            var rowErrors = new List<ImportRowError>();

            if (name is null) rowErrors.Add(new(line, "Nom", "Nom obligatoire."));
            if (unit is null) rowErrors.Add(new(line, "Unite", "Unité obligatoire."));
            if (sku is null) rowErrors.Add(new(line, "Reference", "Référence obligatoire."));
            else if (existingSkus.Contains(sku)) rowErrors.Add(new(line, "Reference", $"La référence {sku} existe déjà."));
            else if (!skusInFile.Add(sku)) rowErrors.Add(new(line, "Reference", $"La référence {sku} apparaît deux fois dans le fichier."));

            decimal Number(string column)
            {
                var raw = table.Get(row, column);
                if (raw is null) return 0m;
                if (CsvTable.TryParseDecimal(raw, out var value) && value >= 0) return value;
                rowErrors.Add(new(line, column, $"Nombre positif attendu, reçu « {raw} »."));
                return 0m;
            }

            var threshold = Number("Seuil");
            var reorder = Number("QuantiteReappro");
            var cost = Number("CoutUnitaire");
            var initial = Number("StockInitial");

            Guid? supplierId = null;
            if (table.Get(row, "Fournisseur") is { } supplierName)
            {
                if (suppliers.TryGetValue(CsvTable.Normalize(supplierName), out var id)) supplierId = id;
                else rowErrors.Add(new(line, "Fournisseur", $"Fournisseur inconnu : {supplierName}."));
            }

            if (rowErrors.Count > 0) { errors.AddRange(rowErrors); continue; }
            commands.Add(new CreateProductCommand(name!, sku!, unit!, threshold, reorder, cost, supplierId, initial));
        }

        if (dryRun || errors.Count > 0)
            return new ImportReport(dryRun, table.Rows.Count, dryRun && errors.Count == 0 ? commands.Count : 0, errors);

        // Tout dans une transaction : un échec en cours de route annule les produits déjà créés.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var imported = 0;
        try
        {
            foreach (var command in commands)
            {
                await products.CreateAsync(command, ct);
                imported++;
            }
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            await transaction.RollbackAsync(ct);
            var failedLine = table.Rows.Count > imported ? table.Rows[imported].Line : 0;
            return new ImportReport(false, table.Rows.Count, 0, [new ImportRowError(failedLine, null, ex.Message)]);
        }

        return new ImportReport(false, table.Rows.Count, imported, []);
    }
}
