namespace NyangoPress.Application.Inventory;

/// <summary>
/// Utilisateur qui réalise l'opération (auteur des mouvements de stock, réceptions...).
/// Implémenté côté Api à partir du jeton JWT. Petit contrat local au module Stocks :
/// pourra être remplacé par le ICurrentUser de Dev 1 sans changer les services.
/// </summary>
public interface IOperatorContext
{
    /// <summary>Null si personne n'est connecté (job en arrière-plan, test...).</summary>
    Guid? UserId { get; }
}
