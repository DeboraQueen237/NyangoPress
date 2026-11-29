namespace NyangoPress.Shared.Knowledge;

public sealed record StainGuideDto(
    Guid Id,
    string Stain,
    string Fabric,
    IReadOnlyList<string> Steps,
    string? Products,
    string? Warning,
    string? Keywords);

public sealed record SaveStainGuideRequest(
    string Stain,
    string Fabric,
    string Steps,
    string? Products,
    string? Warning,
    string? Keywords,
    bool IsActive = true);
