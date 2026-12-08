using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Settings;
using NyangoPress.Domain.Catalog;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Equipments;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Settings;
using NyangoPress.Domain.Suppliers;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Infrastructure.Seed;
using DomainEquipment = NyangoPress.Domain.Equipments.Equipment;

namespace NyangoPress.Infrastructure.Catalog;

public sealed class CatalogSeeder(AppDbContext db) : ISeeder
{
    public int Order => 50;

    public async Task SeedAsync(CancellationToken ct)
    {
        if (!await db.Set<GarmentType>().AnyAsync(ct))
        {
            var garments = new List<GarmentType>
            {
                new() { BranchId = DefaultBranch.Id, Code = "SHIRT", Name = "Chemise / Polo", NameEn = "Shirt / Polo", Category = "Hauts", Icon = "Checkroom", ImageUrl = "_content/NyangoPress.UI/garments/shirt.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "TROUSERS", Name = "Pantalon / Jean", NameEn = "Trousers / Jeans", Category = "Bas", Icon = "Straighten", ImageUrl = "_content/NyangoPress.UI/garments/trousers.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "SUIT", Name = "Costume complet (2 pièces)", NameEn = "Full Suit (2 pcs)", Category = "Ensembles", Icon = "DryCleaning", ImageUrl = "_content/NyangoPress.UI/garments/suit.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "DRESS", Name = "Robe classique", NameEn = "Classic Dress", Category = "Robes", Icon = "Woman", ImageUrl = "_content/NyangoPress.UI/garments/dress.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "EVENING_DRESS", Name = "Robe de soirée / Mariage", NameEn = "Evening / Wedding Gown", Category = "Cérémonie", Icon = "AutoAwesome", ImageUrl = "_content/NyangoPress.UI/garments/dress.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "BOUBOU", Name = "Grand Boubou / Tenue traditionnelle", NameEn = "Traditional Boubou / Attire", Category = "Traditionnels", Icon = "Style", ImageUrl = "_content/NyangoPress.UI/garments/boubou.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "JACKET", Name = "Veste / Blazer / Manteau", NameEn = "Jacket / Blazer / Coat", Category = "Hauts", Icon = "WorkOutline", ImageUrl = "_content/NyangoPress.UI/garments/coat.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "SWEATER", Name = "Pull / Maille délicate", NameEn = "Sweater / Knitwear", Category = "Hauts", Icon = "Checkroom", ImageUrl = "_content/NyangoPress.UI/garments/sweater.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "SKIRT", Name = "Jupe plissée / Tailleur", NameEn = "Pleated / Tailored Skirt", Category = "Bas", Icon = "Woman", ImageUrl = "_content/NyangoPress.UI/garments/skirt.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "TIE", Name = "Cravate / Écharpe / Foulard", NameEn = "Tie / Scarf", Category = "Accessoires", Icon = "Style", ImageUrl = "_content/NyangoPress.UI/garments/tie.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "DUVET", Name = "Couette / Édredon", NameEn = "Duvet / Comforter", Category = "Maison", Icon = "Bed", ImageUrl = "_content/NyangoPress.UI/garments/duvet.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "CURTAIN", Name = "Rideau (le panneau)", NameEn = "Curtain (per panel)", Category = "Maison", Icon = "Curtains", ImageUrl = "_content/NyangoPress.UI/garments/curtain.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "CARPET", Name = "Tapis / Descentes de lit", NameEn = "Carpet / Rug", Category = "Maison", Icon = "Layers", ImageUrl = "_content/NyangoPress.UI/garments/carpet.svg", IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "LEATHER", Name = "Article en cuir / Daim", NameEn = "Leather / Suede Item", Category = "Spécial", Icon = "VerifiedUser", ImageUrl = "_content/NyangoPress.UI/garments/coat.svg", IsActive = true },
            };
            db.Set<GarmentType>().AddRange(garments);
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Set<ServiceType>().AnyAsync(ct))
        {
            var services = new List<ServiceType>
            {
                new() { BranchId = DefaultBranch.Id, Code = "WASH_IRON", Name = "Lavage + Repassage", NameEn = "Wash & Iron", StandardHours = 24, IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "DRY_CLEAN", Name = "Nettoyage à sec", NameEn = "Dry Cleaning", StandardHours = 36, IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "IRON_ONLY", Name = "Repassage seul", NameEn = "Ironing Only", StandardHours = 12, IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "STAIN_CARE", Name = "Détachage intensif + Lavage", NameEn = "Intensive Stain Removal + Wash", StandardHours = 48, IsActive = true },
                new() { BranchId = DefaultBranch.Id, Code = "ALTERATION", Name = "Retouche / Couture", NameEn = "Tailoring / Alteration", StandardHours = 48, IsActive = true },
            };
            db.Set<ServiceType>().AddRange(services);
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Set<PriceEntry>().AnyAsync(ct))
        {
            var garments = await db.Set<GarmentType>().ToListAsync(ct);
            var services = await db.Set<ServiceType>().ToListAsync(ct);

            var matrix = new Dictionary<(string, string), decimal>
            {
                [("SHIRT", "WASH_IRON")] = 1000m,
                [("SHIRT", "DRY_CLEAN")] = 1500m,
                [("SHIRT", "IRON_ONLY")] = 500m,
                [("SHIRT", "STAIN_CARE")] = 2000m,
                [("SHIRT", "ALTERATION")] = 1500m,
                [("TROUSERS", "WASH_IRON")] = 1200m,
                [("TROUSERS", "DRY_CLEAN")] = 1800m,
                [("TROUSERS", "IRON_ONLY")] = 600m,
                [("TROUSERS", "STAIN_CARE")] = 2200m,
                [("TROUSERS", "ALTERATION")] = 1500m,
                [("SUIT", "WASH_IRON")] = 3500m,
                [("SUIT", "DRY_CLEAN")] = 4500m,
                [("SUIT", "IRON_ONLY")] = 2000m,
                [("SUIT", "STAIN_CARE")] = 5500m,
                [("SUIT", "ALTERATION")] = 3500m,
                [("DRESS", "WASH_IRON")] = 2000m,
                [("DRESS", "DRY_CLEAN")] = 3000m,
                [("DRESS", "IRON_ONLY")] = 1000m,
                [("DRESS", "STAIN_CARE")] = 3500m,
                [("DRESS", "ALTERATION")] = 2500m,
                [("EVENING_DRESS", "WASH_IRON")] = 5000m,
                [("EVENING_DRESS", "DRY_CLEAN")] = 7500m,
                [("EVENING_DRESS", "IRON_ONLY")] = 3000m,
                [("EVENING_DRESS", "STAIN_CARE")] = 9000m,
                [("EVENING_DRESS", "ALTERATION")] = 5000m,
                [("BOUBOU", "WASH_IRON")] = 2500m,
                [("BOUBOU", "DRY_CLEAN")] = 3500m,
                [("BOUBOU", "IRON_ONLY")] = 1500m,
                [("BOUBOU", "STAIN_CARE")] = 4500m,
                [("BOUBOU", "ALTERATION")] = 2500m,
                [("JACKET", "WASH_IRON")] = 2000m,
                [("JACKET", "DRY_CLEAN")] = 3000m,
                [("JACKET", "IRON_ONLY")] = 1000m,
                [("JACKET", "STAIN_CARE")] = 3500m,
                [("JACKET", "ALTERATION")] = 2500m,
                [("DUVET", "WASH_IRON")] = 5000m,
                [("DUVET", "DRY_CLEAN")] = 7000m,
                [("DUVET", "IRON_ONLY")] = 2500m,
                [("DUVET", "STAIN_CARE")] = 8000m,
                [("DUVET", "ALTERATION")] = 4000m,
                [("CURTAIN", "WASH_IRON")] = 3000m,
                [("CURTAIN", "DRY_CLEAN")] = 4500m,
                [("CURTAIN", "IRON_ONLY")] = 1500m,
                [("CURTAIN", "STAIN_CARE")] = 5000m,
                [("CURTAIN", "ALTERATION")] = 3000m,
                [("LEATHER", "WASH_IRON")] = 6000m,
                [("LEATHER", "DRY_CLEAN")] = 8000m,
                [("LEATHER", "IRON_ONLY")] = 3500m,
                [("LEATHER", "STAIN_CARE")] = 9500m,
                [("LEATHER", "ALTERATION")] = 6000m,
            };

            foreach (var g in garments)
            {
                foreach (var s in services)
                {
                    var price = matrix.TryGetValue((g.Code, s.Code), out var val) ? val : 1500m;
                    db.Set<PriceEntry>().Add(new PriceEntry
                    {
                        BranchId = DefaultBranch.Id,
                        GarmentTypeId = g.Id,
                        ServiceTypeId = s.Id,
                        BasePrice = price,
                        IsActive = true
                    });
                }
            }
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Set<Promotion>().AnyAsync(ct))
        {
            db.Set<Promotion>().AddRange(
                new Promotion { BranchId = DefaultBranch.Id, Code = "NYANGO10", Name = "Bienvenue NyangoPress (-10%)", DiscountPercent = 10m, EndsAt = DateTime.UtcNow.AddMonths(3), IsActive = true },
                new Promotion { BranchId = DefaultBranch.Id, Code = "BIENVENUE15", Name = "Offre Fidélité (-15%)", DiscountPercent = 15m, EndsAt = DateTime.UtcNow.AddMonths(3), IsActive = true },
                new Promotion { BranchId = DefaultBranch.Id, Code = "VIP20", Name = "Avantage VIP & Hôtels (-20%)", DiscountPercent = 20m, MaxDiscount = 15000m, EndsAt = DateTime.UtcNow.AddMonths(6), IsActive = true }
            );
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Set<Surcharge>().AnyAsync(ct))
        {
            db.Set<Surcharge>().AddRange(
                new Surcharge { BranchId = DefaultBranch.Id, Code = "EXPRESS", Name = "Traitement Express (+50%)", Coefficient = 0.50m, IsActive = true },
                new Surcharge { BranchId = DefaultBranch.Id, Code = "BULKY", Name = "Article Volumineux (+35%)", Coefficient = 0.35m, IsActive = true }
            );
            await db.SaveChangesAsync(ct);
        }
    }
}

public sealed class EquipmentAndOperationsSeeder(AppDbContext db) : ISeeder
{
    public int Order => 55;

    public async Task SeedAsync(CancellationToken ct)
    {
        var defaults = new Dictionary<string, string>
        {
            [SettingKeys.CompanyName] = "NyangoPress Douala",
            [SettingKeys.CompanyPhone] = "+237 699 00 11 22",
            [SettingKeys.CompanyEmail] = "contact@nyangopress.cm",
            [SettingKeys.CompanyAddress] = "Rue Joss, Bonanjo — Douala, Cameroun",
            [SettingKeys.TicketFooter] = "Merci de votre confiance. Retrait sous 30 jours. Conditions générales disponibles à l'accueil."
        };
        var existingKeys = await db.Set<Setting>()
            .Where(s => s.BranchId == DefaultBranch.Id)
            .Select(s => s.Key)
            .ToListAsync(ct);

        foreach (var kv in defaults)
        {
            if (!existingKeys.Contains(kv.Key))
            {
                db.Set<Setting>().Add(new Setting
                {
                    BranchId = DefaultBranch.Id,
                    Key = kv.Key,
                    Value = kv.Value
                });
            }
        }
        await db.SaveChangesAsync(ct);

        if (!await db.Set<DomainEquipment>().AnyAsync(ct))
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var eq1 = new DomainEquipment
            {
                BranchId = DefaultBranch.Id,
                Code = "EQ-LAV-01",
                Name = "Laveuse Industrielle Girbau 25kg",
                Category = "Lavage",
                Brand = "Girbau",
                SerialNumber = "GRB-2025-8841",
                Status = EquipmentStatus.Operational,
                PurchaseDate = today.AddMonths(-14),
                MaintenanceIntervalDays = 90,
                LastMaintenanceOn = today.AddDays(-85),
                Notes = "Laveuse principale zone linge blanc & costumes."
            };
            eq1.Maintenances.Add(new EquipmentMaintenance
            {
                BranchId = DefaultBranch.Id,
                PerformedOn = today.AddDays(-85),
                Description = "Détartrage tambour, contrôle joints et courroie",
                Cost = 35000m,
                Provider = "CamerTech Pressing",
                IsRepair = false
            });

            var eq2 = new DomainEquipment
            {
                BranchId = DefaultBranch.Id,
                Code = "EQ-SEC-01",
                Name = "Machine Nettoyage à Sec Perchloréthylène 18kg",
                Category = "Nettoyage à sec",
                Brand = "Böwe",
                SerialNumber = "BW-2024-4190",
                Status = EquipmentStatus.Operational,
                PurchaseDate = today.AddMonths(-22),
                MaintenanceIntervalDays = 60,
                LastMaintenanceOn = today.AddDays(-64),
                Notes = "Contrôle filtres et distillation requis."
            };

            var eq3 = new DomainEquipment
            {
                BranchId = DefaultBranch.Id,
                Code = "EQ-REP-01",
                Name = "Table à Repasser Aspirante + Chaudière Vapeur",
                Category = "Repassage",
                Brand = "Pony",
                SerialNumber = "PNY-2025-1102",
                Status = EquipmentStatus.Operational,
                PurchaseDate = today.AddMonths(-8),
                MaintenanceIntervalDays = 120,
                LastMaintenanceOn = today.AddDays(-30),
                Notes = "Poste finition chemises & robes de soirée."
            };

            var eq4 = new DomainEquipment
            {
                BranchId = DefaultBranch.Id,
                Code = "EQ-DET-01",
                Name = "Table à Détacher Professionnelle Double Pistolet",
                Category = "Détachage",
                Brand = "Battistella",
                SerialNumber = "BAT-2025-0512",
                Status = EquipmentStatus.Operational,
                PurchaseDate = today.AddMonths(-10),
                MaintenanceIntervalDays = 90,
                LastMaintenanceOn = today.AddDays(-20)
            };

            db.Set<DomainEquipment>().AddRange(eq1, eq2, eq3, eq4);
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Set<Supplier>().AnyAsync(ct))
        {
            var sup1 = new Supplier
            {
                BranchId = DefaultBranch.Id,
                Name = "CamChimie Pro Douala",
                ContactName = "M. Henri Ndongo",
                Email = "commandes@camchimie.nyangopress.local",
                Phone = "+237 677 88 99 00",
                WhatsApp = "+237677889900",
                Address = "Zone Industrielle Bonabéri, Douala",
                LeadTimeDays = 2,
                IsActive = true
            };
            var sup2 = new Supplier
            {
                BranchId = DefaultBranch.Id,
                Name = "Emballages & Cintres du Littoral",
                ContactName = "Mme Mireille Fotso",
                Email = "ventes@emballages.nyangopress.local",
                Phone = "+237 699 44 55 66",
                WhatsApp = "+237699445566",
                Address = "Akwa Nord, Douala",
                LeadTimeDays = 3,
                IsActive = true
            };
            db.Set<Supplier>().AddRange(sup1, sup2);
            await db.SaveChangesAsync(ct);

            if (!await db.Set<Product>().AnyAsync(ct))
            {
                var specs = new[]
                {
                    ("Lessive Liquide Pro Concentrée", "DET-LESS-20L", "bidon 20L", 14m, 5m, 10m, 18500m, sup1.Id),
                    ("Solvant Nettoyage à Sec Doux", "SOLV-SEC-25L", "bidon 25L", 3m, 4m, 8m, 42000m, sup1.Id),
                    ("Détachant Enzymatique Multi-Taches", "DET-ENZ-5L", "flacon 5L", 8m, 3m, 6m, 12000m, sup1.Id),
                    ("Housses Plastiques Protection Costumes", "EMB-HOUS-500", "rouleau", 2m, 3m, 10m, 9500m, sup2.Id),
                    ("Cintres Métalliques Renforcés", "EMB-CIN-250", "carton 250", 11m, 4m, 10m, 7500m, sup2.Id)
                };

                foreach (var (name, sku, unit, initialQty, minT, reorderQ, cost, supId) in specs)
                {
                    var p = new Product
                    {
                        BranchId = DefaultBranch.Id,
                        Name = name,
                        Sku = sku,
                        Unit = unit,
                        MinThreshold = minT,
                        ReorderQuantity = reorderQ,
                        UnitCost = cost,
                        DefaultSupplierId = supId,
                        IsActive = true
                    };
                    p.ApplyMovement(StockMovementType.Entry, initialQty, DefaultBranch.Id, "Stock initial démonstration");
                    db.Set<Product>().Add(p);
                }
                await db.SaveChangesAsync(ct);
            }
        }
    }
}
