using NyangoPress.Infrastructure.Suppliers;
using Xunit;

namespace NyangoPress.UnitTests.Suppliers;

public class SupplierRulesTests
{
    [Theory]
    [InlineData("+237 6 99 12 34 56", "+237699123456")]
    [InlineData("+237-699.12.34.56", "+237699123456")]
    public void Un_numero_international_est_normalise(string saisi, string attendu)
        => Assert.Equal(attendu, SupplierService.NormalizePhone(saisi, "téléphone"));

    [Theory]
    [InlineData("699123456")]   // sans indicatif
    [InlineData("+2376ABC")]    // lettres
    [InlineData("+12")]         // trop court
    public void Un_numero_invalide_est_refuse(string saisi)
        => Assert.Throws<ArgumentException>(() => SupplierService.NormalizePhone(saisi, "téléphone"));

    [Fact]
    public void Un_numero_vide_reste_vide()
        => Assert.Null(SupplierService.NormalizePhone("  ", "téléphone"));
}
