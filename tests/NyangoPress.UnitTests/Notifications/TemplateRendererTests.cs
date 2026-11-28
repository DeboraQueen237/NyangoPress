using NyangoPress.Application.Notifications;
using Xunit;

namespace NyangoPress.UnitTests.Notifications;

public class TemplateRendererTests
{
    private readonly TemplateRenderer _renderer = new();

    [Fact]
    public void Remplace_les_variables()
    {
        var result = _renderer.Render(
            "Bonjour {{CustomerName}}, ticket {{TicketNumber}}.",
            new Dictionary<string, string> { ["CustomerName"] = "Awa", ["TicketNumber"] = "T-0042" });

        Assert.Equal("Bonjour Awa, ticket T-0042.", result.Text);
        Assert.Empty(result.MissingVariables);
    }

    [Theory]
    [InlineData("{{customer_name}}")]
    [InlineData("{{customerName}}")]
    [InlineData("{{ CustomerName }}")]
    public void Tolere_les_differentes_ecritures(string template)
    {
        var result = _renderer.Render(template, new Dictionary<string, string> { ["CustomerName"] = "Awa" });

        Assert.Equal("Awa", result.Text);
    }

    [Fact]
    public void Une_variable_manquante_est_videe_et_signalee()
    {
        var result = _renderer.Render("Bonjour {{CustomerName}} {{Inconnue}}!", new Dictionary<string, string> { ["CustomerName"] = "Awa" });

        Assert.Equal("Bonjour Awa !", result.Text);
        Assert.Equal(new[] { "Inconnue" }, result.MissingVariables);
    }

    [Fact]
    public void Un_texte_sans_variable_reste_identique()
    {
        var result = _renderer.Render("Aucune variable ici.", new Dictionary<string, string>());

        Assert.Equal("Aucune variable ici.", result.Text);
    }
}
