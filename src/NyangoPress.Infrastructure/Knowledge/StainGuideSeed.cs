using NyangoPress.Domain.Knowledge;

namespace NyangoPress.Infrastructure.Knowledge;

/// <summary>
/// Fiches de départ (insérées au démarrage si la table est vide). Conseils généraux de détachage :
/// toujours tester d'abord sur une partie cachée du vêtement. Le manager peut les compléter.
/// </summary>
public static class StainGuideSeed
{
    private static StainGuideEntry E(string stain, string fabric, string steps, string? products, string? warning, string? keywords = null)
        => new() { Stain = stain, Fabric = fabric, Steps = steps, Products = products, Warning = warning, Keywords = keywords, BranchId = Guid.Empty };

    public static IEnumerable<StainGuideEntry> All() =>
    [
        E("Huile de palme", "Coton",
            "Retirer l'excédent avec une spatule sans frotter.\nSaupoudrer de talc ou de terre de Sommières, laisser agir 30 min, brosser.\nAppliquer un dégraissant sur l'envers de la tache.\nLaver à la température maximale indiquée sur l'étiquette.",
            "Talc, dégraissant enzymatique, lessive", "Ne pas repasser avant disparition complète : la chaleur fixe la tache.", "huile rouge, graisse, sauce"),
        E("Graisse / huile de cuisine", "Synthétique",
            "Absorber avec du papier absorbant.\nAppliquer du liquide vaisselle pur, masser doucement du bout des doigts.\nRincer à l'eau tiède, puis laver normalement.",
            "Liquide vaisselle, dégraissant", "Éviter l'eau chaude sur les textiles synthétiques délicats.", "friture, beurre, huile"),
        E("Sang", "Tous textiles",
            "Rincer immédiatement à l'eau FROIDE, par l'envers.\nTamponner avec de l'eau froide salée ou un détachant enzymatique.\nLaisser agir 15 min puis laver à froid ou 30 °C.",
            "Eau froide, sel, détachant enzymatique", "Jamais d'eau chaude : elle cuit les protéines et fixe la tache.", "saignement"),
        E("Encre (stylo bille)", "Coton",
            "Poser la tache sur un chiffon blanc.\nTamponner avec de l'alcool à 70° en allant de l'extérieur vers le centre.\nRincer puis laver normalement.",
            "Alcool à 70°, chiffon blanc", "Ne pas frotter : l'encre s'étale. Tester l'alcool sur une couture.", "stylo, bic"),
        E("Encre", "Soie",
            "Ne pas traiter au comptoir : confier au détachage professionnel.\nTamponner seulement avec un linge sec pour absorber l'excédent.",
            null, "Pas d'alcool ni de frottement sur la soie : risque de décoloration irréversible.", "stylo"),
        E("Vin rouge / bissap", "Coton",
            "Éponger sans frotter.\nRincer à l'eau froide par l'envers.\nAppliquer un détachant oxygéné (percarbonate), laisser agir selon la notice.\nLaver à la température maximale de l'étiquette.",
            "Percarbonate de soude, détachant oxygéné", "Pas de savon de Marseille avant rinçage : il peut fixer les tanins.", "bissap, jus, sirop"),
        E("Café / thé", "Tous textiles",
            "Rincer à l'eau froide.\nTamponner avec un mélange eau + vinaigre blanc (1 pour 1).\nLaver normalement.",
            "Vinaigre blanc", "Avec du lait, traiter d'abord comme une tache de protéine (eau froide).", "café au lait"),
        E("Boue / terre rouge", "Coton",
            "Laisser sécher complètement.\nBrosser pour retirer la terre sèche.\nPrétraiter au savon de Marseille, laisser agir 15 min.\nLaver normalement.",
            "Brosse, savon de Marseille", "Ne pas traiter mouillée : on étale la terre dans les fibres.", "latérite, poussière"),
        E("Transpiration / auréoles", "Coton",
            "Tamponner avec de l'eau + bicarbonate de soude ou du vinaigre blanc.\nLaisser agir 30 min.\nLaver à 40 °C.",
            "Bicarbonate de soude, vinaigre blanc", "Pas d'eau de Javel sur les auréoles jaunies : elle les accentue.", "sueur, aisselles, col"),
        E("Rouge à lèvres / maquillage", "Tous textiles",
            "Retirer l'excédent avec une spatule.\nTamponner avec de l'eau micellaire ou un dégraissant.\nRincer et laver normalement.",
            "Eau micellaire, dégraissant", "Ne pas frotter : le pigment s'étale.", "fond de teint, make-up"),
        E("Rouille", "Coton blanc",
            "Appliquer du jus de citron et du sel sur la tache.\nLaisser agir 1 h (au soleil si possible).\nRincer puis laver.",
            "Citron, sel, antirouille textile", "Uniquement sur blanc ou textile grand teint : le citron décolore.", "oxydation"),
        E("Cire de bougie", "Tous textiles",
            "Laisser durcir puis gratter l'excédent.\nPlacer un papier absorbant de chaque côté, repasser fer tiède : la cire passe dans le papier.\nTraiter la trace grasse restante au dégraissant.",
            "Papier absorbant, fer à repasser", "Fer tiède seulement, et jamais directement sur la cire.", "bougie, paraffine"),
        E("Herbe", "Coton",
            "Tamponner avec de l'alcool à 70° ou un détachant enzymatique.\nLaisser agir 15 min.\nLaver normalement.",
            "Alcool à 70°, détachant enzymatique", "Éviter l'eau chaude avant traitement.", "pelouse, foot"),
        E("Tache inconnue", "Tous textiles",
            "Demander au client l'origine et l'ancienneté de la tache.\nCommencer par l'eau froide, puis le traitement le plus doux.\nTester chaque produit sur une couture.\nSignaler la tache sur le ticket (inspection) si elle risque de rester.",
            null, "Ne jamais promettre au client que la tache partira à coup sûr.", "inconnue, mystère")
    ];
}
