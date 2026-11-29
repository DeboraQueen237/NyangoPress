using System.Linq.Expressions;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Suppliers;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Inventory;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Suppliers;

/// <summary>Fiches fournisseurs (J3). Même convention d'erreurs que StockService.</summary>
public sealed class SupplierService(AppDbContext db) : ISupplierService
{
    private static readonly Expression<Func<Supplier, SupplierDto>> ToDto = s => new SupplierDto(
        s.Id, s.Name, s.ContactName, s.Email, s.Phone, s.WhatsApp, s.Address, s.LeadTimeDays, s.Notes, s.IsActive);

    public async Task<IReadOnlyList<SupplierDto>> GetAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        var query = db.Set<Supplier>().AsNoTracking();
        if (!includeInactive)
            query = query.Where(s => s.IsActive);
        return await query.OrderBy(s => s.Name).Select(ToDto).ToListAsync(ct);
    }

    public async Task<SupplierDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == id).Select(ToDto).FirstOrDefaultAsync(ct);

    public async Task<SupplierDto> CreateAsync(SaveSupplierCommand command, CancellationToken ct = default)
    {
        var supplier = new Supplier();
        Apply(supplier, command);
        db.Set<Supplier>().Add(supplier);
        await db.SaveChangesAsync(ct);
        return (await GetByIdAsync(supplier.Id, ct))!;
    }

    public async Task<SupplierDto> UpdateAsync(Guid id, SaveSupplierCommand command, CancellationToken ct = default)
    {
        var supplier = await db.Set<Supplier>().FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new KeyNotFoundException("Fournisseur introuvable.");
        Apply(supplier, command);
        await db.SaveChangesAsync(ct);
        return (await GetByIdAsync(supplier.Id, ct))!;
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var supplier = await db.Set<Supplier>().FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new KeyNotFoundException("Fournisseur introuvable.");
        supplier.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Supplier s, SaveSupplierCommand c)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.LeadTimeDays is < 0 or > 365)
            throw new ArgumentException("Le délai de livraison doit être compris entre 0 et 365 jours.");

        s.Name = StockService.Required(c.Name, 150, "nom");
        s.ContactName = StockService.Clean(c.ContactName, 150);
        s.Email = NormalizeEmail(c.Email);
        s.Phone = NormalizePhone(c.Phone, "téléphone");
        s.WhatsApp = NormalizePhone(c.WhatsApp, "WhatsApp");
        s.Address = StockService.Clean(c.Address, 300);
        s.LeadTimeDays = c.LeadTimeDays;
        s.Notes = StockService.Clean(c.Notes, 1000);
        s.IsActive = c.IsActive;
    }

    private static string? NormalizeEmail(string? value)
    {
        var v = StockService.Clean(value, 200);
        if (v is null) return null;
        return MailAddress.TryCreate(v, out var parsed) && parsed.Address == v
            ? v
            : throw new ArgumentException($"Adresse e-mail invalide : {v}.");
    }

    /// <summary>E.164 : « + » puis 8 à 15 chiffres. Les espaces, points et tirets saisis sont retirés.</summary>
    public static string? NormalizePhone(string? value, string label)
    {
        var v = StockService.Clean(value, 30);
        if (v is null) return null;
        var compact = new string(v.Where(ch => !char.IsWhiteSpace(ch) && ch is not '-' and not '.' and not '(' and not ')').ToArray());
        var digits = compact.StartsWith('+') ? compact[1..] : compact;
        if (!compact.StartsWith('+') || digits.Length is < 8 or > 15 || !digits.All(char.IsAsciiDigit))
            throw new ArgumentException($"Numéro {label} invalide : utilisez le format international, ex. +237 6XX XX XX XX.");
        return compact;
    }
}
