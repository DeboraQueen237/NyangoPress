namespace NyangoPress.Application.Knowledge;

/// <summary>Assistant détachage (INN-02) : recherche de fiches par tache et textile.</summary>
public interface IStainGuideService
{
    Task<IReadOnlyList<StainGuideDto>> SearchAsync(string? query, string? fabric, CancellationToken ct = default);
    Task<StainGuideDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<StainGuideDto> SaveAsync(Guid? id, SaveStainGuideCommand command, CancellationToken ct = default);
}

public sealed record StainGuideDto(Guid Id, string Stain, string Fabric, IReadOnlyList<string> Steps, string? Products, string? Warning, string? Keywords);

/// <param name="Steps">Étapes, une par ligne.</param>
public sealed record SaveStainGuideCommand(string Stain, string Fabric, string Steps, string? Products, string? Warning, string? Keywords, bool IsActive = true);
