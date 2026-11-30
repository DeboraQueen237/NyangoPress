using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Domain.Catalog;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Orders;
using NyangoPress.Infrastructure.Catalog;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Orders;
using Xunit;
using SharedDeliveryOption = NyangoPress.Shared.Orders.DeliveryOption;

namespace NyangoPress.UnitTests.Catalog;

public sealed class CatalogAndRecognitionTests
{
    private static AppDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"catalog-test-{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(opts);
    }

    [Fact]
    public async Task RecognizeAsync_UsesFilenameAndPngDimensions_AgainstRealCatalog()
    {
        await using var db = CreateDb();
        db.Set<GarmentType>().AddRange(
            new GarmentType { BranchId = DefaultBranch.Id, Code = "SHIRT", Name = "Chemise", NameEn = "Shirt", Category = "Hauts", IsActive = true },
            new GarmentType { BranchId = DefaultBranch.Id, Code = "EVENING_DRESS", Name = "Robe de soirée", NameEn = "Evening Gown", Category = "Cérémonie", IsActive = true },
            new GarmentType { BranchId = DefaultBranch.Id, Code = "SUIT", Name = "Costume", NameEn = "Suit", Category = "Ensembles", IsActive = true });
        await db.SaveChangesAsync();

        // En-tête PNG 400x900 (silhouette portrait)
        var png = new byte[32];
        png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), 400);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), 900);

        var recognizer = new GarmentRecognitionService(db);
        var suggestions = await recognizer.RecognizeAsync(
            new RecognizeGarmentRequest(Convert.ToBase64String(png), "robe-soiree-client.png", "image/png"));

        Assert.NotEmpty(suggestions);
        Assert.Equal("EVENING_DRESS", suggestions[0].GarmentCode);
        Assert.Contains("400x900", suggestions[0].AnalysisNote);
    }

    [Fact]
    public async Task CatalogPricingService_UsesDatabaseTariffsAndPromotions()
    {
        await using var db = CreateDb();
        var g = new GarmentType { BranchId = DefaultBranch.Id, Code = "SHIRT", Name = "Chemise Test", NameEn = "Shirt", IsActive = true };
        var s = new ServiceType { BranchId = DefaultBranch.Id, Code = "WASH_IRON", Name = "Lavage", NameEn = "Wash", StandardHours = 24, IsActive = true };
        db.Set<GarmentType>().Add(g);
        db.Set<ServiceType>().Add(s);
        db.Set<PriceEntry>().Add(new PriceEntry { BranchId = DefaultBranch.Id, GarmentTypeId = g.Id, ServiceTypeId = s.Id, BasePrice = 1200m, IsActive = true });
        db.Set<Promotion>().Add(new Promotion { BranchId = DefaultBranch.Id, Code = "TEST25", Name = "Promo 25%", DiscountPercent = 25m, IsActive = true });
        db.Set<Surcharge>().Add(new Surcharge { BranchId = DefaultBranch.Id, Code = "EXPRESS", Name = "Express", Coefficient = 0.50m, IsActive = true });
        await db.SaveChangesAsync();

        var pricing = new CatalogPricingService(db);
        var res = await pricing.CalculateAsync(new NyangoPress.Application.Common.OrderDraft(
            Guid.NewGuid(),
            SharedDeliveryOption.StorePickup,
            0m,
            0m,
            false,
            "TEST25",
            [new("SHIRT", "WASH_IRON", IsExpress: false, IsBulky: false)]));

        Assert.Single(res.Lines);
        Assert.Equal(1200m, res.Lines[0].BasePriceFcfa);
        Assert.Equal(300m, res.DiscountFcfa);
        Assert.Equal(900m, res.TotalFcfa);
    }
}
