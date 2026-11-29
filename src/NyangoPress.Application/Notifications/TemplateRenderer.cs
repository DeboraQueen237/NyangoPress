using System.Text.RegularExpressions;

namespace NyangoPress.Application.Notifications;

public interface ITemplateRenderer
{
    RenderResult Render(string template, IReadOnlyDictionary<string, string> variables);
}

/// <param name="Text">Texte final, variables remplacées.</param>
/// <param name="MissingVariables">Variables présentes dans le modèle mais non fournies (remplacées par du vide).</param>
public sealed record RenderResult(string Text, IReadOnlyList<string> MissingVariables);

/// <summary>
/// Remplace les variables {{Nom}} d'un modèle.
/// Tolérant sur l'écriture : {{CustomerName}}, {{customerName}}, {{customer_name}} et {{ CustomerName }}
/// désignent la même variable. Une variable manquante est remplacée par du vide et signalée.
/// </summary>
public sealed partial class TemplateRenderer : ITemplateRenderer
{
    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_\.]+)\s*\}\}")]
    private static partial Regex Placeholder();

    public RenderResult Render(string template, IReadOnlyDictionary<string, string> variables)
    {
        if (string.IsNullOrEmpty(template))
            return new RenderResult(string.Empty, []);

        var lookup = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in variables)
            lookup[Normalize(key)] = value ?? string.Empty;

        var missing = new List<string>();
        var text = Placeholder().Replace(template, match =>
        {
            var name = match.Groups[1].Value;
            if (lookup.TryGetValue(Normalize(name), out var value))
                return value;

            if (!missing.Contains(name))
                missing.Add(name);
            return string.Empty;
        });

        return new RenderResult(text, missing);
    }

    public static string Normalize(string name)
        => name.Replace("_", string.Empty).Replace(".", string.Empty).ToLowerInvariant();
}
