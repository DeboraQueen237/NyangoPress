using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Domain.Catalog;
using NyangoPress.Domain.Common;
using NyangoPress.Infrastructure.Common;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Orders;

namespace NyangoPress.Infrastructure.Catalog;

public sealed class CatalogService(AppDbContext db, IFileStorage? fileStorage = null)
{
    public async Task<CatalogBundleDto> GetBundleAsync(bool activeOnly, CancellationToken ct = default)
    {
        IQueryable<GarmentType> garmentsQ = db.Set<GarmentType>().AsNoTracking();
        IQueryable<ServiceType> servicesQ = db.Set<ServiceType>().AsNoTracking();
        IQueryable<PriceEntry> pricesQ = db.Set<PriceEntry>().AsNoTracking().Include(p => p.GarmentType).Include(p => p.ServiceType);
        IQueryable<Promotion> promosQ = db.Set<Promotion>().AsNoTracking();
        IQueryable<Surcharge> surchargesQ = db.Set<Surcharge>().AsNoTracking();

        if (activeOnly)
        {
            garmentsQ = garmentsQ.Where(x => x.IsActive);
            servicesQ = servicesQ.Where(x => x.IsActive);
            pricesQ = pricesQ.Where(x => x.IsActive);
            promosQ = promosQ.Where(x => x.IsActive);
            surchargesQ = surchargesQ.Where(x => x.IsActive);
        }

        var garments = await garmentsQ.OrderBy(x => x.Category).ThenBy(x => x.Name)
            .Select(x => new CatalogGarmentDto(x.Id, x.Code, x.Name, x.NameEn, x.Category, x.Icon, x.IsActive, x.ImageUrl))
            .ToListAsync(ct);

        var services = await servicesQ.OrderBy(x => x.StandardHours).ThenBy(x => x.Name)
            .Select(x => new CatalogServiceDto(x.Id, x.Code, x.Name, x.NameEn, x.StandardHours, x.IsActive))
            .ToListAsync(ct);

        var prices = await pricesQ
            .OrderBy(x => x.GarmentType != null ? x.GarmentType.Name : "")
            .ThenBy(x => x.ServiceType != null ? x.ServiceType.Name : "")
            .Select(x => new CatalogPriceDto(
                x.Id,
                x.GarmentTypeId,
                x.GarmentType != null ? x.GarmentType.Code : "",
                x.GarmentType != null ? x.GarmentType.Name : "",
                x.ServiceTypeId,
                x.ServiceType != null ? x.ServiceType.Code : "",
                x.ServiceType != null ? x.ServiceType.Name : "",
                x.BasePrice,
                x.IsActive))
            .ToListAsync(ct);

        var promos = await promosQ.OrderBy(x => x.Code)
            .Select(x => new CatalogPromotionDto(x.Id, x.Code, x.Name, x.DiscountPercent, x.DiscountAmount, x.MaxDiscount, x.StartsAt, x.EndsAt, x.IsActive))
            .ToListAsync(ct);

        var surcharges = await surchargesQ.OrderBy(x => x.Code)
            .Select(x => new CatalogSurchargeDto(x.Id, x.Code, x.Name, x.Coefficient, x.IsActive))
            .ToListAsync(ct);

        return new CatalogBundleDto(garments, services, prices, promos, surcharges);
    }

    public async Task<Result<CatalogGarmentDto>> SaveGarmentAsync(Guid? id, UpsertCatalogGarmentRequest req, CancellationToken ct = default)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(req.Name))
            return Dev2Result.Failure<CatalogGarmentDto>("Catalog.InvalidGarment", "Le code et le nom de l'habit sont obligatoires.");

        var dup = await db.Set<GarmentType>().AnyAsync(x => x.Code == code && (!id.HasValue || x.Id != id.Value), ct);
        if (dup)
            return Dev2Result.Failure<CatalogGarmentDto>("Catalog.DuplicateCode", $"Le code {code} existe déjà.");

        GarmentType entity;
        if (id.HasValue)
        {
            entity = await db.Set<GarmentType>().FirstOrDefaultAsync(x => x.Id == id.Value, ct)
                ?? throw new InvalidOperationException("Type d'habit introuvable.");
        }
        else
        {
            entity = new GarmentType { BranchId = DefaultBranch.Id };
            db.Set<GarmentType>().Add(entity);
        }

        entity.Code = code;
        entity.Name = req.Name.Trim();
        entity.NameEn = string.IsNullOrWhiteSpace(req.NameEn) ? entity.Name : req.NameEn.Trim();
        entity.Category = string.IsNullOrWhiteSpace(req.Category) ? "Hauts" : req.Category.Trim();
        entity.Icon = string.IsNullOrWhiteSpace(req.Icon) ? "Checkroom" : req.Icon.Trim();

        if (!string.IsNullOrWhiteSpace(req.ImageUrl))
        {
            var img = req.ImageUrl.Trim();
            if (img.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) && fileStorage is not null)
            {
                var commaIdx = img.IndexOf(',');
                if (commaIdx > 0)
                {
                    var header = img[5..commaIdx];
                    var contentType = header.Split(';')[0];
                    var rawBytes = Convert.FromBase64String(img[(commaIdx + 1)..]);
                    using var ms = new MemoryStream(rawBytes);
                    var saved = await fileStorage.SaveAsync(ms, contentType, "catalog/garments", ct);
                    entity.ImageUrl = saved.IsSuccess
                        ? $"/api/files/{saved.Value}"
                        : DefaultStyleImageFor(code, entity.Category);
                }
                else
                {
                    entity.ImageUrl = DefaultStyleImageFor(code, entity.Category);
                }
            }
            else
            {
                entity.ImageUrl = img;
            }
        }
        else if (string.IsNullOrWhiteSpace(entity.ImageUrl))
        {
            entity.ImageUrl = DefaultStyleImageFor(code, entity.Category);
        }

        entity.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        // Créer automatiquement la grille tarifaire pour tout nouveau vêtement afin qu'il soit immédiatement exploitable en Caisse & Dépôt
        var basePrice = req.DefaultBasePrice is > 0m ? req.DefaultBasePrice.Value : 1500m;
        var existingServiceIds = await db.Set<PriceEntry>()
            .Where(p => p.GarmentTypeId == entity.Id)
            .Select(p => p.ServiceTypeId)
            .ToListAsync(ct);

        if (existingServiceIds.Count == 0 || req.DefaultBasePrice is > 0m)
        {
            var services = await db.Set<ServiceType>().Where(s => s.IsActive).ToListAsync(ct);
            var addedAny = false;
            foreach (var svc in services)
            {
                if (existingServiceIds.Contains(svc.Id)) continue;
                var computed = svc.Code switch
                {
                    "DRY_CLEAN" => Math.Round(basePrice * 1.4m / 50m) * 50m,
                    "IRON_ONLY" => Math.Round(basePrice * 0.55m / 50m) * 50m,
                    "STAIN_CARE" => Math.Round(basePrice * 1.6m / 50m) * 50m,
                    "ALTERATION" => Math.Round(basePrice * 1.2m / 50m) * 50m,
                    _ => basePrice
                };
                db.Set<PriceEntry>().Add(new PriceEntry
                {
                    BranchId = DefaultBranch.Id,
                    GarmentTypeId = entity.Id,
                    ServiceTypeId = svc.Id,
                    BasePrice = Math.Max(500m, computed),
                    IsActive = true
                });
                addedAny = true;
            }
            if (addedAny) await db.SaveChangesAsync(ct);
        }

        return Result.Success(new CatalogGarmentDto(entity.Id, entity.Code, entity.Name, entity.NameEn, entity.Category, entity.Icon, entity.IsActive, entity.ImageUrl));
    }

    public static string DefaultStyleImageFor(string code, string? category = null)
    {
        var c = (code ?? string.Empty).ToUpperInvariant();
        if (c.Contains("SUIT") || c.Contains("COSTUME")) return "_content/NyangoPress.UI/garments/suit.svg";
        if (c.Contains("TROUSER") || c.Contains("PANT") || c.Contains("JEAN")) return "_content/NyangoPress.UI/garments/trousers.svg";
        if (c.Contains("DRESS") || c.Contains("ROBE")) return "_content/NyangoPress.UI/garments/dress.svg";
        if (c.Contains("BOUBOU") || c.Contains("TRAD") || c.Contains("KABA")) return "_content/NyangoPress.UI/garments/boubou.svg";
        if (c.Contains("COAT") || c.Contains("JACKET") || c.Contains("VESTE") || c.Contains("LEATHER")) return "_content/NyangoPress.UI/garments/coat.svg";
        if (c.Contains("DUVET") || c.Contains("COUETTE") || c.Contains("DRAP")) return "_content/NyangoPress.UI/garments/duvet.svg";
        if (c.Contains("CURTAIN") || c.Contains("RIDEAU")) return "_content/NyangoPress.UI/garments/curtain.svg";
        if (c.Contains("CARPET") || c.Contains("TAPIS")) return "_content/NyangoPress.UI/garments/carpet.svg";
        if (c.Contains("SWEATER") || c.Contains("PULL")) return "_content/NyangoPress.UI/garments/sweater.svg";
        if (c.Contains("SKIRT") || c.Contains("JUPE")) return "_content/NyangoPress.UI/garments/skirt.svg";
        if (c.Contains("TIE") || c.Contains("CRAVATE") || c.Contains("SCARF")) return "_content/NyangoPress.UI/garments/tie.svg";
        return category?.Contains("Maison", StringComparison.OrdinalIgnoreCase) == true
            ? "_content/NyangoPress.UI/garments/duvet.svg"
            : "_content/NyangoPress.UI/garments/shirt.svg";
    }

    public async Task<Result<CatalogServiceDto>> SaveServiceAsync(Guid? id, UpsertCatalogServiceRequest req, CancellationToken ct = default)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(req.Name))
            return Dev2Result.Failure<CatalogServiceDto>("Catalog.InvalidService", "Le code et le nom du service sont obligatoires.");

        var dup = await db.Set<ServiceType>().AnyAsync(x => x.Code == code && (!id.HasValue || x.Id != id.Value), ct);
        if (dup)
            return Dev2Result.Failure<CatalogServiceDto>("Catalog.DuplicateCode", $"Le code {code} existe déjà.");

        ServiceType entity;
        if (id.HasValue)
        {
            entity = await db.Set<ServiceType>().FirstOrDefaultAsync(x => x.Id == id.Value, ct)
                ?? throw new InvalidOperationException("Service introuvable.");
        }
        else
        {
            entity = new ServiceType { BranchId = DefaultBranch.Id };
            db.Set<ServiceType>().Add(entity);
        }

        entity.Code = code;
        entity.Name = req.Name.Trim();
        entity.NameEn = string.IsNullOrWhiteSpace(req.NameEn) ? entity.Name : req.NameEn.Trim();
        entity.StandardHours = Math.Clamp(req.StandardHours, 1, 240);
        entity.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        return Result.Success(new CatalogServiceDto(entity.Id, entity.Code, entity.Name, entity.NameEn, entity.StandardHours, entity.IsActive));
    }

    public async Task<Result<CatalogPriceDto>> SavePriceAsync(UpsertCatalogPriceRequest req, CancellationToken ct = default)
    {
        if (req.BasePrice < 0m)
            return Dev2Result.Failure<CatalogPriceDto>("Catalog.InvalidPrice", "Le tarif ne peut pas être négatif.");

        var garment = await db.Set<GarmentType>().FirstOrDefaultAsync(x => x.Id == req.GarmentTypeId, ct);
        var service = await db.Set<ServiceType>().FirstOrDefaultAsync(x => x.Id == req.ServiceTypeId, ct);
        if (garment is null || service is null)
            return Dev2Result.Failure<CatalogPriceDto>("Catalog.NotFound", "Habit ou service introuvable.");

        var entity = await db.Set<PriceEntry>()
            .FirstOrDefaultAsync(x => x.GarmentTypeId == req.GarmentTypeId && x.ServiceTypeId == req.ServiceTypeId, ct);

        if (entity is null)
        {
            entity = new PriceEntry
            {
                BranchId = DefaultBranch.Id,
                GarmentTypeId = req.GarmentTypeId,
                ServiceTypeId = req.ServiceTypeId
            };
            db.Set<PriceEntry>().Add(entity);
        }

        entity.BasePrice = req.BasePrice;
        entity.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        return Result.Success(new CatalogPriceDto(
            entity.Id, garment.Id, garment.Code, garment.Name,
            service.Id, service.Code, service.Name, entity.BasePrice, entity.IsActive));
    }

    public async Task<Result<CatalogPromotionDto>> SavePromotionAsync(Guid? id, UpsertCatalogPromotionRequest req, CancellationToken ct = default)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(req.Name))
            return Dev2Result.Failure<CatalogPromotionDto>("Catalog.InvalidPromo", "Code et libellé obligatoires.");

        var dup = await db.Set<Promotion>().AnyAsync(x => x.Code == code && (!id.HasValue || x.Id != id.Value), ct);
        if (dup)
            return Dev2Result.Failure<CatalogPromotionDto>("Catalog.DuplicatePromo", $"Le code promo {code} existe déjà.");

        Promotion entity;
        if (id.HasValue)
        {
            entity = await db.Set<Promotion>().FirstOrDefaultAsync(x => x.Id == id.Value, ct)
                ?? throw new InvalidOperationException("Promotion introuvable.");
        }
        else
        {
            entity = new Promotion { BranchId = DefaultBranch.Id };
            db.Set<Promotion>().Add(entity);
        }

        entity.Code = code;
        entity.Name = req.Name.Trim();
        entity.DiscountPercent = req.DiscountPercent;
        entity.DiscountAmount = req.DiscountAmount;
        entity.MaxDiscount = req.MaxDiscount;
        entity.StartsAt = req.StartsAt;
        entity.EndsAt = req.EndsAt;
        entity.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        return Result.Success(new CatalogPromotionDto(
            entity.Id, entity.Code, entity.Name, entity.DiscountPercent, entity.DiscountAmount,
            entity.MaxDiscount, entity.StartsAt, entity.EndsAt, entity.IsActive));
    }

    public async Task<Result<CatalogSurchargeDto>> SaveSurchargeAsync(Guid? id, UpsertCatalogSurchargeRequest req, CancellationToken ct = default)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(req.Name) || req.Coefficient <= 0m)
            return Dev2Result.Failure<CatalogSurchargeDto>("Catalog.InvalidSurcharge", "Code, nom et coefficient (>0) obligatoires.");

        Surcharge entity;
        if (id.HasValue)
        {
            entity = await db.Set<Surcharge>().FirstOrDefaultAsync(x => x.Id == id.Value, ct)
                ?? throw new InvalidOperationException("Majoration introuvable.");
        }
        else
        {
            entity = new Surcharge { BranchId = DefaultBranch.Id };
            db.Set<Surcharge>().Add(entity);
        }

        entity.Code = code;
        entity.Name = req.Name.Trim();
        entity.Coefficient = req.Coefficient;
        entity.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        return Result.Success(new CatalogSurchargeDto(entity.Id, entity.Code, entity.Name, entity.Coefficient, entity.IsActive));
    }
}

/// <summary>
/// Moteur de tarification réel connecté au catalogue PostgreSQL (avec repli sur DefaultPricingService
/// pour les tests unitaires sans base ou les codes historiques).
/// </summary>
public sealed class CatalogPricingService(AppDbContext db) : IPricingService
{
    private readonly DefaultPricingService _fallback = new();

    public async Task<OrderPricingResult> CalculateAsync(OrderDraft draft, CancellationToken ct = default)
    {
        var garments = await db.Set<GarmentType>().AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
        var services = await db.Set<ServiceType>().AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
        if (garments.Count == 0 || services.Count == 0)
            return await _fallback.CalculateAsync(draft, ct);

        var prices = await db.Set<PriceEntry>().AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
        var surcharges = await db.Set<Surcharge>().AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
        var now = DateTime.UtcNow;
        Promotion? promo = null;
        if (!string.IsNullOrWhiteSpace(draft.PromoCode))
        {
            var code = draft.PromoCode.Trim().ToUpperInvariant();
            promo = await db.Set<Promotion>().AsNoTracking()
                .FirstOrDefaultAsync(x => x.Code == code && x.IsActive
                    && (x.StartsAt == null || x.StartsAt <= now)
                    && (x.EndsAt == null || x.EndsAt >= now), ct);
        }

        var expressBonus = surcharges.FirstOrDefault(s => s.Code == "EXPRESS")?.Coefficient ?? 0.50m;
        var bulkyBonus = surcharges.FirstOrDefault(s => s.Code == "BULKY")?.Coefficient ?? 0.35m;
        var garmentByCode = garments.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);
        var serviceByCode = services.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);
        var priceMap = prices.ToDictionary(p => (p.GarmentTypeId, p.ServiceTypeId), p => p.BasePrice);
        var fallbackBase = await _fallback.CalculateAsync(draft, ct);

        var promoPercent = promo?.DiscountPercent ?? 0m;
        var effectivePercent = Math.Min(60m, Math.Max(draft.CustomerContractDiscountPercent, promoPercent));
        var results = new List<OrderLinePricingResult>(draft.Lines.Count);

        for (var i = 0; i < draft.Lines.Count; i++)
        {
            var line = draft.Lines[i];
            var gCode = line.GarmentCode.Trim().ToUpperInvariant();
            var sCode = line.ServiceCode.Trim().ToUpperInvariant();

            garmentByCode.TryGetValue(gCode, out var g);
            serviceByCode.TryGetValue(sCode, out var s);

            var basePrice = g is not null && s is not null && priceMap.TryGetValue((g.Id, s.Id), out var dbPrice)
                ? dbPrice
                : (i < fallbackBase.Lines.Count ? fallbackBase.Lines[i].BasePriceFcfa : 1500m);

            var multiplier = 1m;
            if (line.IsExpress || draft.IsExpress) multiplier += expressBonus;
            if (line.IsBulky) multiplier += bulkyBonus;

            var gross = RoundFcfa(basePrice * multiplier);
            var surcharge = gross - basePrice;
            var discount = effectivePercent > 0m ? RoundFcfa(gross * (effectivePercent / 100m)) : 0m;
            var final = Math.Max(0m, gross - discount);

            results.Add(new OrderLinePricingResult(
                g?.Code ?? gCode,
                g?.Name ?? fallbackBase.Lines[i].GarmentName,
                s?.Code ?? sCode,
                s?.Name ?? fallbackBase.Lines[i].ServiceName,
                basePrice,
                surcharge,
                discount,
                final,
                s?.StandardHours ?? fallbackBase.Lines[i].StandardHours));
        }

        var subtotal = results.Sum(r => r.BasePriceFcfa + r.SurchargeFcfa);
        var totalDiscount = results.Sum(r => r.DiscountFcfa);
        if (promo?.DiscountAmount is > 0m && effectivePercent == 0m)
        {
            totalDiscount = Math.Min(subtotal, promo.DiscountAmount.Value);
        }
        if (promo?.MaxDiscount is > 0m)
        {
            totalDiscount = Math.Min(totalDiscount, promo.MaxDiscount.Value);
        }

        var deliveryFee = draft.DeliveryOption == DeliveryOption.StorePickup ? 0m : Math.Max(0m, draft.DeliveryFeeFcfa);
        var total = Math.Max(0m, subtotal - totalDiscount + deliveryFee);

        return new OrderPricingResult(results, subtotal, deliveryFee, totalDiscount, total);
    }

    public IReadOnlyList<GarmentOptionDto> GetGarments()
    {
        var items = db.Set<GarmentType>().AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Category).ThenBy(x => x.Name)
            .Select(x => new GarmentOptionDto(x.Code, x.Name, x.NameEn, x.Category, x.ImageUrl))
            .ToList();
        return items.Count > 0 ? items : _fallback.GetGarments();
    }

    public IReadOnlyList<ServiceOptionDto> GetServices()
    {
        var items = db.Set<ServiceType>().AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.StandardHours).ThenBy(x => x.Name)
            .Select(x => new ServiceOptionDto(x.Code, x.Name, x.NameEn, x.StandardHours))
            .ToList();
        return items.Count > 0 ? items : _fallback.GetServices();
    }

    private static decimal RoundFcfa(decimal amount)
        => Math.Round(amount / 50m, MidpointRounding.AwayFromZero) * 50m;
}
