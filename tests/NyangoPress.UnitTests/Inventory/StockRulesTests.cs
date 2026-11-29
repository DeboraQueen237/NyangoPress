using NyangoPress.Domain.Inventory;
using NyangoPress.Infrastructure.Inventory;
using Xunit;

namespace NyangoPress.UnitTests.Inventory;

public class StockRulesTests
{
    [Theory]
    [InlineData(StockMovementType.Entry, 5, 5)]
    [InlineData(StockMovementType.Entry, -5, 5)]
    [InlineData(StockMovementType.Consumption, 3, -3)]
    [InlineData(StockMovementType.Loss, -2, -2)]
    [InlineData(StockMovementType.Adjustment, -4, -4)]
    [InlineData(StockMovementType.InventoryCount, 7, 7)]
    public void Le_signe_depend_du_type_de_mouvement(StockMovementType type, double saisi, double attendu)
        => Assert.Equal((decimal)attendu, StockService.SignedQuantity(type, (decimal)saisi));

    [Fact]
    public void Une_reception_doit_passer_par_un_bon_de_commande()
        => Assert.Throws<ArgumentException>(() => StockService.SignedQuantity(StockMovementType.PurchaseReceipt, 10m));

    [Fact]
    public void Une_quantite_nulle_est_refusee()
        => Assert.Throws<ArgumentException>(() => StockService.SignedQuantity(StockMovementType.Entry, 0m));

    [Fact]
    public void Un_champ_obligatoire_vide_est_refuse()
        => Assert.Throws<ArgumentException>(() => StockService.Required("   ", 50, "nom"));

    [Fact]
    public void Un_champ_obligatoire_est_nettoye()
        => Assert.Equal("Détachant", StockService.Required("  Détachant ", 50, "nom"));
}
