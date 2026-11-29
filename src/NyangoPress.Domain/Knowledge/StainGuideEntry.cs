using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Knowledge;

/// <summary>Fiche de l'assistant détachage (INN-02) : comment traiter une tache sur un type de textile.</summary>
public class StainGuideEntry : BaseEntity
{
    /// <summary>Type de tache, ex. "Huile de palme", "Sang", "Encre".</summary>
    public string Stain { get; set; } = default!;
    /// <summary>Textile concerné, ex. "Coton", "Soie", "Tous textiles".</summary>
    public string Fabric { get; set; } = default!;
    /// <summary>Étapes à suivre, une par ligne.</summary>
    public string Steps { get; set; } = default!;
    public string? Products { get; set; }
    /// <summary>Ce qu'il ne faut surtout pas faire.</summary>
    public string? Warning { get; set; }
    /// <summary>Mots-clés supplémentaires pour la recherche (synonymes, noms locaux).</summary>
    public string? Keywords { get; set; }
    public string Language { get; set; } = "fr";
    public bool IsActive { get; set; } = true;
}
