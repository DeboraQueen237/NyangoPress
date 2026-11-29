using NyangoPress.Application.Audit;

namespace NyangoPress.UnitTests.Audit;

public class CsvTests
{
    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("+cmd", "\"'+cmd\"")]
    [InlineData("-2", "\"'-2\"")]
    [InlineData("@SUM(A1)", "\"'@SUM(A1)\"")]
    [InlineData("normal", "\"normal\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    public void Cells_are_quoted_and_formulas_are_neutralised(string input, string expected)
    {
        Assert.Equal(expected, AuditQueryService.CsvCell(input));
    }

    [Fact]
    public void Empty_cells_stay_empty()
    {
        Assert.Equal("\"\"", AuditQueryService.CsvCell(null));
    }
}
