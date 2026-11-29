namespace NyangoPress.Application.Suppliers;

/// <summary>Fiches fournisseurs (SUP). Utilisé par les endpoints et par Dev 4 pour l'UI.</summary>
public interface ISupplierService
{
    Task<IReadOnlyList<SupplierDto>> GetAsync(bool includeInactive = false, CancellationToken ct = default);
    Task<SupplierDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<SupplierDto> CreateAsync(SaveSupplierCommand command, CancellationToken ct = default);
    Task<SupplierDto> UpdateAsync(Guid id, SaveSupplierCommand command, CancellationToken ct = default);

    /// <summary>Désactivation (pas de suppression) : les anciens bons de commande restent liés.</summary>
    Task DeactivateAsync(Guid id, CancellationToken ct = default);
}

public sealed record SupplierDto(
    Guid Id,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? WhatsApp,
    string? Address,
    int LeadTimeDays,
    string? Notes,
    bool IsActive);

/// <param name="Phone">Format E.164, ex. +2376XXXXXXXX.</param>
public sealed record SaveSupplierCommand(
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? WhatsApp,
    string? Address,
    int LeadTimeDays = 3,
    string? Notes = null,
    bool IsActive = true);
