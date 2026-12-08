namespace NyangoPress.Domain.Common;

/// <summary>
/// Exception abstraite de base pour les règles métier violées dans le domaine NyangoPress.
/// Permet d'intercepter précisément une violation métier sans avaler les erreurs système.
/// </summary>
public abstract class DomainRuleException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Levée lorsqu'on tente d'affecter un vêtement sur un cintre déjà occupé.</summary>
public sealed class StorageLocationOccupiedException(string locationCode)
    : DomainRuleException("Storage.Occupied", $"L'emplacement {locationCode} est déjà occupé par un autre vêtement.")
{
    public string LocationCode { get; } = locationCode;
}

/// <summary>Levée lorsqu'un lien public de suivi livraison est expiré après validation de la commande.</summary>
public sealed class TrackingLinkExpiredException(string ticketNumber)
    : DomainRuleException("Tracking.Expired", $"Le lien de suivi de la commande {ticketNumber} a expiré après validation.")
{
    public string TicketNumber { get; } = ticketNumber;
}

/// <summary>Levée lorsqu'un retrait est tenté avec un solde restant impayé sans autorisation.</summary>
public sealed class InsufficientOrderPaymentException(decimal missingAmountFcfa)
    : DomainRuleException("Order.BalanceDue", $"Solde insuffisant : il reste {missingAmountFcfa:N0} FCFA à régler.")
{
    public decimal MissingAmountFcfa { get; } = missingAmountFcfa;
}
