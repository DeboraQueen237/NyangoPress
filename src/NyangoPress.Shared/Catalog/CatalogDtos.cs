namespace NyangoPress.Shared.Catalog;

public sealed record CatalogGarmentDto(
    Guid Id,
    string Code,
    string Name,
    string NameEn,
    string Category,
    string Icon,
    bool IsActive,
    string ImageUrl = "_content/NyangoPress.UI/garments/shirt.svg");

public sealed record UpsertCatalogGarmentRequest(
    string Code,
    string Name,
    string NameEn,
    string Category,
    string Icon,
    bool IsActive,
    string? ImageUrl = null,
    decimal? DefaultBasePrice = null);

public sealed record CatalogServiceDto(
    Guid Id,
    string Code,
    string Name,
    string NameEn,
    int StandardHours,
    bool IsActive);

public sealed record UpsertCatalogServiceRequest(
    string Code,
    string Name,
    string NameEn,
    int StandardHours,
    bool IsActive);

public sealed record CatalogPriceDto(
    Guid Id,
    Guid GarmentTypeId,
    string GarmentCode,
    string GarmentName,
    Guid ServiceTypeId,
    string ServiceCode,
    string ServiceName,
    decimal BasePrice,
    bool IsActive);

public sealed record UpsertCatalogPriceRequest(
    Guid GarmentTypeId,
    Guid ServiceTypeId,
    decimal BasePrice,
    bool IsActive);

public sealed record CatalogPromotionDto(
    Guid Id,
    string Code,
    string Name,
    decimal? DiscountPercent,
    decimal? DiscountAmount,
    decimal? MaxDiscount,
    DateTime? StartsAt,
    DateTime? EndsAt,
    bool IsActive);

public sealed record UpsertCatalogPromotionRequest(
    string Code,
    string Name,
    decimal? DiscountPercent,
    decimal? DiscountAmount,
    decimal? MaxDiscount,
    DateTime? StartsAt,
    DateTime? EndsAt,
    bool IsActive);

public sealed record CatalogSurchargeDto(
    Guid Id,
    string Code,
    string Name,
    decimal Coefficient,
    bool IsActive);

public sealed record UpsertCatalogSurchargeRequest(
    string Code,
    string Name,
    decimal Coefficient,
    bool IsActive);

public sealed record CatalogBundleDto(
    IReadOnlyList<CatalogGarmentDto> Garments,
    IReadOnlyList<CatalogServiceDto> Services,
    IReadOnlyList<CatalogPriceDto> Prices,
    IReadOnlyList<CatalogPromotionDto> Promotions,
    IReadOnlyList<CatalogSurchargeDto> Surcharges);

public sealed record GarmentSuggestionDto(
    string GarmentCode,
    string GarmentName,
    string GarmentNameEn,
    double Confidence,
    string AnalysisNote);

public sealed record RecognizeGarmentRequest(
    string ImageBase64,
    string? FileName,
    string? ContentType);
