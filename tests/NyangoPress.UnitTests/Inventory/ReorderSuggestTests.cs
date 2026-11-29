using NyangoPress.Infrastructure.Inventory;
using Xunit;

namespace NyangoPress.UnitTests.Inventory;

public class ReorderSuggestTests
{
    [Theory]
    [InlineData(2, 5, 10, 0, 10)]   // quantité de réappro plus grande que le manque
    [InlineData(1, 10, 5, 0, 19)]   // on remonte à 2 × seuil
    [InlineData(2, 5, 10, 2, 8)]    // commandes en cours déduites
    [InlineData(20, 5, 10, 0, 0)]   // stock suffisant : rien
    [InlineData(3, 5, 10, 4, 0)]    // stock + en commande au-dessus du seuil : rien
    [InlineData(0, 0, 0, 0, 0)]     // produit sans seuil ni réappro
    public void Suggest_retourne_la_quantite_conseillee(decimal onHand, decimal threshold, decimal reorder, decimal onOrder, decimal expected)
        => Assert.Equal(expected, ReorderService.Suggest(onHand, threshold, reorder, onOrder));
}
