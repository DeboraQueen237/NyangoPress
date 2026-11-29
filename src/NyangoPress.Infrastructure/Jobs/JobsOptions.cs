namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Section "Jobs" de la configuration : réglages des tâches planifiées de Dev 5.
/// Toutes les valeurs ont un défaut raisonnable : rien n'est obligatoire.
/// </summary>
public sealed class JobsOptions
{
    public const string SectionName = "Jobs";

    /// <summary>Fuseau horaire utilisé pour « aujourd'hui » et l'heure des tâches (IANA).</summary>
    public string TimeZone { get; set; } = "Africa/Douala";

    /// <summary>Nom de l'agence affiché dans les messages (en attendant une entité Agence partagée).</summary>
    public string BranchName { get; set; } = "NyangoPress";

    public string OpeningHours { get; set; } = "lun.-sam. 8h-19h";

    /// <summary>Indicatif ajouté aux numéros saisis sans « + » (9 chiffres au Cameroun).</summary>
    public string DefaultCountryCode { get; set; } = "237";

    /// <summary>Jours de garde gratuite après « prête ». Les rappels J-2, J-1, jour J visent la fin de cette période.</summary>
    public int FreeStorageDays { get; set; } = 7;

    /// <summary>Rappels avant la fin de la garde gratuite (en jours restants).</summary>
    public int[] PickupReminderDaysLeft { get; set; } = [2, 1, 0];

    /// <summary>Relances d'abandon (RG-06), en jours depuis « prête ».</summary>
    public int[] AbandonmentReminderDays { get; set; } = [14, 30];

    /// <summary>Jour du dernier avis, et délai annoncé avant que les articles soient déclarés non réclamés.</summary>
    public int AbandonmentFinalNoticeDay { get; set; } = 60;
    public int AbandonmentDeadlineDays { get; set; } = 90;

    /// <summary>Client « inactif » : pas de visite depuis ce nombre de jours (relance marketing).</summary>
    public int InactiveCustomerDays { get; set; } = 60;
    /// <summary>Au-delà, on ne relance plus (client perdu, éviter le spam).</summary>
    public int InactiveCustomerMaxDays { get; set; } = 365;
    /// <summary>Nombre maximum de relances par exécution.</summary>
    public int InactiveCustomerBatchSize { get; set; } = 200;
}
