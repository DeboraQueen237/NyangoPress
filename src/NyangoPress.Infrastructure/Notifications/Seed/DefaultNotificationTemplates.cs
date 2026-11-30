using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Infrastructure.Notifications.Seed;

/// <summary>
/// Modèles d'origine en français et en anglais, insérés au démarrage s'ils n'existent pas.
/// Le manager pourra les modifier ensuite (ils ne sont jamais écrasés).
/// Pour chaque clé : un modèle E-mail (objet + texte) et un modèle SMS (texte court),
/// le texte SMS étant aussi utilisé pour WhatsApp et l'in-app.
/// </summary>
public static class DefaultNotificationTemplates
{
    private sealed record Entry(string Key, string SubjectFr, string SubjectEn, string TextFr, string TextEn);

    private static readonly Entry[] Entries =
    [
        new(NotificationTemplateKeys.AccountCreated,
            "Votre compte NyangoPress", "Your NyangoPress account",
            "Bonjour {{UserName}}, votre compte NyangoPress a été créé. Mot de passe temporaire : {{TemporaryPassword}}. Connectez-vous ici : {{LoginUrl}}. Vous devrez le changer à la première connexion.",
            "Hello {{UserName}}, your NyangoPress account has been created. Temporary password: {{TemporaryPassword}}. Sign in here: {{LoginUrl}}. You will be asked to change it at first sign-in."),

        new(NotificationTemplateKeys.PasswordReset,
            "Réinitialisation de votre mot de passe", "Reset your password",
            "Bonjour {{UserName}}, pour réinitialiser votre mot de passe, ouvrez ce lien : {{ResetUrl}} (valable {{ExpiresInMinutes}} minutes). Si vous n'êtes pas à l'origine de cette demande, ignorez ce message.",
            "Hello {{UserName}}, to reset your password, open this link: {{ResetUrl}} (valid for {{ExpiresInMinutes}} minutes). If you did not request this, please ignore this message."),

        new(NotificationTemplateKeys.TwoFactorEnabled,
            "Double authentification activée", "Two-factor authentication enabled",
            "Bonjour {{UserName}}, la double authentification vient d'être activée sur votre compte NyangoPress. Si ce n'est pas vous, prévenez immédiatement votre responsable.",
            "Hello {{UserName}}, two-factor authentication has just been enabled on your NyangoPress account. If this wasn't you, tell your manager immediately."),

        new(NotificationTemplateKeys.OrderCreated,
            "Commande {{TicketNumber}} bien reçue", "Order {{TicketNumber}} received",
            "Bonjour {{CustomerName}}, nous avons bien reçu vos {{ItemCount}} article(s), ticket n° {{TicketNumber}}. Retrait prévu le {{EstimatedDate}}. Suivi : {{TrackingUrl}}",
            "Hello {{CustomerName}}, we have received your {{ItemCount}} item(s), ticket no. {{TicketNumber}}. Expected ready on {{EstimatedDate}}. Track it: {{TrackingUrl}}"),

        new(NotificationTemplateKeys.OrderStatusChanged,
            "Commande {{TicketNumber}} : {{StatusLabel}}", "Order {{TicketNumber}}: {{StatusLabel}}",
            "Bonjour {{CustomerName}}, votre commande {{TicketNumber}} est maintenant : {{StatusLabel}}. Suivi : {{TrackingUrl}}",
            "Hello {{CustomerName}}, your order {{TicketNumber}} is now: {{StatusLabel}}. Track it: {{TrackingUrl}}"),

        new(NotificationTemplateKeys.OrderReady,
            "Votre commande {{TicketNumber}} est prête", "Your order {{TicketNumber}} is ready",
            "Bonne nouvelle {{CustomerName}} ! Votre commande {{TicketNumber}} est prête. Vous pouvez la retirer à {{BranchName}} ({{OpeningHours}}).",
            "Good news {{CustomerName}}! Your order {{TicketNumber}} is ready. You can pick it up at {{BranchName}} ({{OpeningHours}})."),

        new(NotificationTemplateKeys.PickupReminder,
            "Rappel : votre commande {{TicketNumber}} vous attend", "Reminder: your order {{TicketNumber}} is waiting",
            "Rappel : {{CustomerName}}, votre commande {{TicketNumber}} vous attend à {{BranchName}}. Il vous reste {{DaysLeft}} jour(s) pour la retirer.",
            "Reminder: {{CustomerName}}, your order {{TicketNumber}} is waiting for you at {{BranchName}}. You have {{DaysLeft}} day(s) left to pick it up."),

        new(NotificationTemplateKeys.OrderAbandoned,
            "Votre commande {{TicketNumber}} n'a pas été retirée", "Your order {{TicketNumber}} has not been collected",
            "{{CustomerName}}, votre commande {{TicketNumber}} est prête depuis {{DaysSinceReady}} jours et n'a pas encore été retirée. Merci de passer la récupérer à {{BranchName}}.",
            "{{CustomerName}}, your order {{TicketNumber}} has been ready for {{DaysSinceReady}} days and has not been collected yet. Please pick it up at {{BranchName}}."),

        new(NotificationTemplateKeys.OrderAbandonedFinal,
            "Dernier avis pour la commande {{TicketNumber}}", "Final notice for order {{TicketNumber}}",
            "Dernier avis : {{CustomerName}}, sans retrait de votre commande {{TicketNumber}} avant le {{Deadline}}, les articles seront considérés comme non réclamés et pourront être mis aux enchères, conformément à nos conditions.",
            "Final notice: {{CustomerName}}, if your order {{TicketNumber}} is not collected by {{Deadline}}, the items will be considered unclaimed and may be auctioned, in accordance with our terms."),

        new(NotificationTemplateKeys.DeliveryScheduled,
            "Livraison de votre commande {{TicketNumber}}", "Delivery of your order {{TicketNumber}}",
            "Bonjour {{CustomerName}}, la livraison de votre commande {{TicketNumber}} est prévue {{DeliveryWindow}}. Livreur : {{DriverName}}.",
            "Hello {{CustomerName}}, delivery of your order {{TicketNumber}} is scheduled {{DeliveryWindow}}. Driver: {{DriverName}}."),

        new(NotificationTemplateKeys.DeliveryOnTheWay,
            "Votre commande {{TicketNumber}} est en route", "Your order {{TicketNumber}} is on its way",
            "{{CustomerName}}, votre commande {{TicketNumber}} est en route ! Suivez le livreur : {{TrackingUrl}}",
            "{{CustomerName}}, your order {{TicketNumber}} is on its way! Follow the driver: {{TrackingUrl}}"),

        new(NotificationTemplateKeys.DeliveryNear,
            "Le livreur arrive", "Your driver is arriving",
            "{{CustomerName}}, le livreur arrive dans quelques minutes avec votre commande {{TicketNumber}}. Code de remise : {{DeliveryCode}}.",
            "{{CustomerName}}, the driver will arrive in a few minutes with your order {{TicketNumber}}. Handover code: {{DeliveryCode}}."),

        new(NotificationTemplateKeys.DeliveryDelivered,
            "Commande {{TicketNumber}} livrée", "Order {{TicketNumber}} delivered",
            "{{CustomerName}}, votre commande {{TicketNumber}} a été livrée. Merci de votre confiance !",
            "{{CustomerName}}, your order {{TicketNumber}} has been delivered. Thank you for your trust!"),

        new(NotificationTemplateKeys.PaymentReceived,
            "Paiement reçu — commande {{TicketNumber}}", "Payment received — order {{TicketNumber}}",
            "Merci {{CustomerName}} ! Paiement de {{Amount}} reçu pour la commande {{TicketNumber}}. Reste à payer : {{Balance}}.",
            "Thank you {{CustomerName}}! Payment of {{Amount}} received for order {{TicketNumber}}. Balance due: {{Balance}}."),

        new(NotificationTemplateKeys.PaymentDue,
            "Montant restant à régler — commande {{TicketNumber}}", "Amount due — order {{TicketNumber}}",
            "Bonjour {{CustomerName}}, un montant de {{Amount}} reste à régler pour la commande {{TicketNumber}}. Merci de régulariser lors du retrait.",
            "Hello {{CustomerName}}, an amount of {{Amount}} is still due for order {{TicketNumber}}. Please settle it at pickup."),

        new(NotificationTemplateKeys.InvoiceIssued,
            "Votre facture {{InvoiceNumber}}", "Your invoice {{InvoiceNumber}}",
            "Bonjour {{CustomerName}}, votre facture {{InvoiceNumber}} d'un montant de {{Amount}} est disponible. Échéance : {{DueDate}}.",
            "Hello {{CustomerName}}, your invoice {{InvoiceNumber}} for {{Amount}} is available. Due date: {{DueDate}}."),

        new(NotificationTemplateKeys.LoyaltyPointsEarned,
            "Vous avez gagné {{Points}} points", "You earned {{Points}} points",
            "{{CustomerName}}, vous avez gagné {{Points}} points de fidélité. Nouveau solde : {{Balance}} points.",
            "{{CustomerName}}, you earned {{Points}} loyalty points. New balance: {{Balance}} points."),

        new(NotificationTemplateKeys.LoyaltyTierChanged,
            "Nouveau niveau de fidélité : {{TierName}}", "New loyalty tier: {{TierName}}",
            "Félicitations {{CustomerName}} ! Vous passez au niveau {{TierName}} de notre programme de fidélité.",
            "Congratulations {{CustomerName}}! You have reached the {{TierName}} tier of our loyalty programme."),

        new(NotificationTemplateKeys.LoyaltyPointsExpiring,
            "Vos points expirent bientôt", "Your points expire soon",
            "{{CustomerName}}, {{Points}} de vos points de fidélité expirent le {{ExpiryDate}}. Pensez à les utiliser !",
            "{{CustomerName}}, {{Points}} of your loyalty points expire on {{ExpiryDate}}. Don't forget to use them!"),

        new(NotificationTemplateKeys.StockLow,
            "Stock bas : {{ProductName}}", "Low stock: {{ProductName}}",
            "Stock bas : {{ProductName}}, il reste {{Quantity}} {{Unit}} (seuil : {{Threshold}} {{Unit}}).",
            "Low stock: {{ProductName}}, {{Quantity}} {{Unit}} left (threshold: {{Threshold}} {{Unit}})."),

        new(NotificationTemplateKeys.StockOut,
            "Rupture de stock : {{ProductName}}", "Out of stock: {{ProductName}}",
            "Rupture de stock : {{ProductName}} est épuisé. Pensez à passer commande.",
            "Out of stock: {{ProductName}} has run out. Please place an order."),

        new(NotificationTemplateKeys.EquipmentMaintenanceDue,
            "Maintenance à prévoir : {{EquipmentName}}", "Maintenance due: {{EquipmentName}}",
            "Maintenance à prévoir : {{EquipmentName}}, échéance le {{DueDate}}. Pensez à planifier l'intervention.",
            "Maintenance due: {{EquipmentName}}, due on {{DueDate}}. Please schedule the service."),

        new(NotificationTemplateKeys.PurchaseOrderSent,
            "Bon de commande {{PurchaseOrderNumber}} — NyangoPress", "Purchase order {{PurchaseOrderNumber}} — NyangoPress",
            "Bonjour {{SupplierName}}, voici notre bon de commande {{PurchaseOrderNumber}} :\n{{Lines}}\nTotal : {{Total}}. Livraison souhaitée le {{ExpectedDate}}. Merci.",
            "Hello {{SupplierName}}, here is our purchase order {{PurchaseOrderNumber}}:\n{{Lines}}\nTotal: {{Total}}. Requested delivery date: {{ExpectedDate}}. Thank you."),

        new(NotificationTemplateKeys.InactiveCustomer,
            "Vous nous manquez !", "We miss you!",
            "{{CustomerName}}, cela fait {{DaysSinceLastVisit}} jours que nous ne vous avons pas vu ! Vos vêtements méritent le meilleur : on vous attend chez NyangoPress.",
            "{{CustomerName}}, it's been {{DaysSinceLastVisit}} days since your last visit! Your clothes deserve the best: we look forward to seeing you at NyangoPress."),

        new(NotificationTemplateKeys.PromoCampaign,
            "Offre spéciale NyangoPress : {{PromoCode}}", "Special NyangoPress offer: {{PromoCode}}",
            "{{CustomMessage}}\n\nRépondez STOP pour ne plus recevoir nos offres.",
            "{{CustomMessage}}\n\nReply STOP to unsubscribe from promotional messages."),

        new(NotificationTemplateKeys.SystemTest,
            "Test NyangoPress", "NyangoPress test",
            "Bonjour {{Name}}, ceci est un message de test NyangoPress envoyé le {{SentAt}}. Si vous le lisez, le canal fonctionne.",
            "Hello {{Name}}, this is a NyangoPress test message sent on {{SentAt}}. If you can read it, the channel works."),

        new(NotificationTemplateKeys.MarketingCampaign,
            "Offre NyangoPress : {{CampaignCode}}", "NyangoPress offer: {{CampaignCode}}",
            "Bonjour {{CustomerName}}, profitez de {{Reduction}} sur votre prochain dépôt avec le code {{CampaignCode}}, valable jusqu'au {{EndDate}}. À bientôt chez NyangoPress !",
            "Hello {{CustomerName}}, enjoy {{Reduction}} off your next drop-off with code {{CampaignCode}}, valid until {{EndDate}}. See you soon at NyangoPress!")
    ];

    /// <summary>
    /// Anciens textes par défaut remplacés depuis. Au démarrage, un modèle encore identique à l'un d'eux
    /// (donc jamais modifié par le manager) est mis à jour vers le nouveau texte.
    /// </summary>
    public static readonly IReadOnlyList<(string Key, string Language, string OldBody)> PreviousBodies =
    [
        (NotificationTemplateKeys.PurchaseOrderSent, "fr",
            "Bonjour {{SupplierName}}, veuillez trouver notre bon de commande {{PurchaseOrderNumber}}. Livraison souhaitée le {{ExpectedDate}}. Merci."),
        (NotificationTemplateKeys.PurchaseOrderSent, "en",
            "Hello {{SupplierName}}, please find our purchase order {{PurchaseOrderNumber}}. Requested delivery date: {{ExpectedDate}}. Thank you.")
    ];

    public static IEnumerable<NotificationTemplate> All()
    {
        foreach (var e in Entries)
        {
            yield return New(e.Key, NotificationChannel.Email, "fr", e.SubjectFr, e.TextFr);
            yield return New(e.Key, NotificationChannel.Email, "en", e.SubjectEn, e.TextEn);
            yield return New(e.Key, NotificationChannel.Sms, "fr", null, e.TextFr);
            yield return New(e.Key, NotificationChannel.Sms, "en", null, e.TextEn);
        }
    }

    private static NotificationTemplate New(string key, NotificationChannel channel, string language, string? subject, string body)
        => new()
        {
            Key = key,
            Channel = channel,
            Language = language,
            Subject = subject,
            Body = body,
            IsActive = true,
            BranchId = Guid.Empty // modèles communs à toutes les succursales
        };
}
