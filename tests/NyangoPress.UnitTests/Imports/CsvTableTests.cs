using NyangoPress.Infrastructure.Imports;
using Xunit;

namespace NyangoPress.UnitTests.Imports;

public class CsvTableTests
{
    [Fact]
    public void Point_virgule_entetes_sans_accents_ni_casse()
    {
        var table = CsvTable.Parse("Nom;Référence;Unité\r\nLessive;LES-01;kg\r\n");

        Assert.True(table.HasColumn("reference"));
        Assert.True(table.HasColumn("Unite"));
        var (line, row) = table.Rows.Single();
        Assert.Equal(2, line);
        Assert.Equal("LES-01", table.Get(row, "Reference"));
    }

    [Fact]
    public void Virgule_guillemets_et_bom()
    {
        var table = CsvTable.Parse("﻿Nom,Fournisseur\n\"Cintres, lot de 50\",\"Sodeco \"\"Douala\"\"\"\n");

        var (_, row) = table.Rows.Single();
        Assert.Equal("Cintres, lot de 50", table.Get(row, "Nom"));
        Assert.Equal("Sodeco \"Douala\"", table.Get(row, "Fournisseur"));
    }

    [Fact]
    public void Lignes_vides_ignorees_et_numeros_de_ligne_conserves()
    {
        var table = CsvTable.Parse("Nom;Reference\nA;1\n;\nB;2");

        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(4, table.Rows[1].Line);
        Assert.Null(table.Get(table.Rows[0].Values, "Inexistante"));
    }

    [Theory]
    [InlineData("2500", 2500)]
    [InlineData("2 500,50", 2500.50)]
    [InlineData("12.5", 12.5)]
    public void Nombres_au_format_francais_ou_anglais(string raw, decimal expected)
    {
        Assert.True(CsvTable.TryParseDecimal(raw, out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    public void Fichier_vide_refuse()
        => Assert.Throws<ArgumentException>(() => CsvTable.Parse(""));
}
