# Notifications : canaux, modèles, comptes

Propriétaire : **Dev 5 (Erwan)**. Le contrat `INotificationService` est figé : toute modification passe par une PR dédiée annoncée dans le groupe.

## Principe
1. Un module émet un **événement** (ex. `OrderStatusChanged`) ou appelle directement `INotificationService.SendAsync(NotificationRequest)`.
2. Le moteur choisit les **canaux** selon les préférences et le consentement du client, rend le **modèle** dans sa **langue**, et écrit le message dans la table d'envoi (**outbox**, table `notification_messages`).
3. Un job **Hangfire** envoie, enregistre chaque tentative, relance avec attente croissante (1 min, 5 min, 30 min), puis bascule vers un **canal de secours** (WhatsApp → SMS → e-mail).

```
SendAsync ──► notification_messages (Pending) ──► OutboxProcessor (Hangfire : immédiat + chaque minute)
                                                      │
                                     EmailChannel / WhatsAppChannel / SmsChannel / InAppChannel
                                                      │
                     échec ► nouvelle tentative (1 min, 5 min, 30 min) ► canal de secours ► Failed
                     succès ► Sent ► (webhook fournisseur, J3) ► Delivered
```

## Canaux
| Canal | Fournisseur | État |
|---|---|---|
| E-mail | SMTP via MailKit (Mailpit en développement) | **Réel (J2)**, pièces jointes en J3 |
| In-app | Table `in_app_notifications` + SignalR | **Réel (J2)**, temps réel SignalR en J4 |
| WhatsApp | WhatsApp Business Cloud API (Meta) ou Twilio | Factice (logs) jusqu'au J3 ; **modèles approuvés** obligatoires pour écrire en premier |
| SMS | Africa's Talking ou Twilio | Factice (logs) jusqu'au J3 |

## Règles de choix des canaux
- Un canal **refusé par le client n'est jamais utilisé**, même s'il est demandé explicitement.
- `Channels` renseigné : on envoie sur tous ces canaux, sans secours automatique.
- `Channels` vide, destinataire **client** : un seul canal principal (préféré, sinon WhatsApp → SMS → e-mail) et bascule en cas d'échec.
- `Channels` vide, destinataire **employé ou contact direct** (fournisseur) : in-app + e-mail.

## Comment envoyer un message (Dev 1, 2, 3)

Injectez `INotificationService` et appelez `SendAsync` :

```csharp
public class EmployeeService(INotificationService notifications) { ... }

await notifications.SendAsync(new NotificationRequest
{
    TemplateKey = NotificationTemplateKeys.AccountCreated,
    Recipient   = NotificationRecipient.ForUser(user.Id, user.FullName, user.Email, user.PhoneNumber, user.Language),
    Variables   = new Dictionary<string, string>
    {
        ["UserName"] = user.UserName!,
        ["TemporaryPassword"] = tempPassword,
        ["LoginUrl"] = loginUrl
    },
    Channels = [NotificationChannel.Email],
    Priority = NotificationPriority.High
}, ct);
```

Points importants :

- **Ne bloque pas, ne plante pas** : `SendAsync` écrit en file et rend la main. Une panne WhatsApp, SMS ou SMTP ne lève pas d'exception ; les nouvelles tentatives et le secours sont automatiques.
- **SendAsync enregistre** (`SaveChanges`) : appelez-le **après** vos propres modifications, ou à l'intérieur de votre transaction.
- **Langue** : `Recipient.Language` (`"fr"` ou `"en"`) ; à défaut de modèle dans la langue, le français est utilisé.
- **Montants et dates** : formatez-les avant (ex. `"12 500 FCFA"`, `"28/11/2026"`). Le module ne calcule rien.
- **Pièces jointes** : enregistrez d'abord le fichier avec `IFileStorage`, puis passez sa clé dans `NotificationAttachment` (envoi effectif à partir du J3).
- **Anti-doublon** : renseignez `CorrelationId` (ex. `$"payment:{payment.Id}"`) ; un événement rejoué n'envoie pas deux fois.
- **Envoi différé** : `ScheduledFor`. `CancelPendingAsync(correlationId)` annule ce qui n'est pas encore parti (ex. rappels d'une commande déjà retirée).

## Modèles disponibles et variables attendues

Utilisez les constantes `NotificationTemplateKeys`. Les noms de variables sont tolérants : `{{CustomerName}}` et `{{customer_name}}` sont équivalents. Chaque modèle existe en **FR et EN**, pour l'e-mail (objet + texte) et en version courte (SMS, WhatsApp, in-app). Le manager pourra les modifier.

| Clé | Envoyé par | Variables |
|---|---|---|
| `account.created` | Dev 1 | UserName, TemporaryPassword, LoginUrl |
| `account.password-reset` | Dev 1 | UserName, ResetUrl, ExpiresInMinutes |
| `account.2fa-enabled` | Dev 1 | UserName |
| `order.created` | Dev 2 | CustomerName, TicketNumber, ItemCount, EstimatedDate, TrackingUrl |
| `order.status-changed` | Dev 5 (événement de Dev 2) | CustomerName, TicketNumber, StatusLabel, TrackingUrl |
| `order.ready` | Dev 5 (événement de Dev 2) | CustomerName, TicketNumber, BranchName, OpeningHours |
| `order.pickup-reminder` | Dev 5 (job J-2, J-1, jour J) | CustomerName, TicketNumber, DaysLeft, BranchName |
| `order.abandoned` | Dev 5 (job J+1, J+7, J+30) | CustomerName, TicketNumber, DaysSinceReady, BranchName |
| `order.abandoned-final` | Dev 5 (job, avant enchères) | CustomerName, TicketNumber, Deadline |
| `delivery.scheduled` | Dev 2 | CustomerName, TicketNumber, DeliveryWindow, DriverName |
| `delivery.on-the-way` | Dev 2 | CustomerName, TicketNumber, TrackingUrl |
| `delivery.near` | Dev 2 | CustomerName, TicketNumber, DeliveryCode |
| `delivery.delivered` | Dev 2 | CustomerName, TicketNumber |
| `payment.received` | Dev 3 | CustomerName, TicketNumber, Amount, Balance (+ reçu PDF) |
| `payment.due` | Dev 3 | CustomerName, TicketNumber, Amount |
| `invoice.issued` | Dev 3 | CustomerName, InvoiceNumber, Amount, DueDate |
| `loyalty.points-earned` | Dev 3 | CustomerName, Points, Balance |
| `loyalty.tier-changed` | Dev 3 | CustomerName, TierName |
| `loyalty.points-expiring` | Dev 3 | CustomerName, Points, ExpiryDate |
| `stock.low` / `stock.out` | Dev 5 | ProductName, Quantity, Unit, Threshold |
| `supplier.purchase-order` | Dev 5 | SupplierName, PurchaseOrderNumber, Lines, Total, ExpectedDate (+ PDF) |
| `customer.inactive` | Dev 5 (job) | CustomerName, DaysSinceLastVisit |
| `system.test` | Technique | Name, SentAt |

Besoin d'un autre modèle ? Demandez à Dev 5 : il ajoute la clé et les textes FR/EN.

## Rappels et relances (paramétrables, J4)
- Heure d'envoi des rappels : 09:00 par défaut.
- Relances d'abandon : J+1, J+7, J+30, avis final ; passage « Non réclamé » à J+60 (valeurs par défaut).
- Aucune relance si la commande est livrée, annulée, ou si le client s'est désinscrit de tous les canaux marketing (les messages transactionnels restent envoyés sur au moins un canal).

## Configuration

`appsettings.Development.json` (pas de secret ici) :

```json
"Notifications": { "UseFake": false, "ConnectionStringName": "DefaultConnection" },
"Smtp": { "Host": "localhost", "Port": 1025, "Security": "None", "FromAddress": "no-reply@nyangopress.local", "FromName": "NyangoPress" }
```

- `UseFake: true` (par défaut) : rien n'est envoyé, aucune dépendance (Hangfire, SMTP). Utilisé par les tests.
- Mots de passe et jetons (SMTP réel, WhatsApp, SMS) : **User Secrets uniquement**.
- Tableau de bord Hangfire : `/hangfire` (depuis ton PC en développement ; Admin ou Manager ailleurs).
- Test rapide : `POST /api/notifications/test` (Admin ou Manager), puis ouvrir Mailpit sur http://localhost:8025.

## Dans les tests

Avec `Notifications:UseFake = true`, `FakeNotificationService` garde les demandes en mémoire :

```csharp
var fake = factory.Services.GetRequiredService<FakeNotificationService>();
Assert.Contains(fake.Sent, r => r.TemplateKey == NotificationTemplateKeys.AccountCreated);
```

## Comptes à créer
1. **Meta for Developers** → application WhatsApp Business ; numéro dédié ; compte entreprise vérifié ; soumettre les modèles (catégorie *utility*). **Délai de validation : prévoir plusieurs jours.**
2. **SMS** : compte Africa's Talking (ou Twilio), clé d'API, identifiant d'expéditeur.
3. **SMTP** : Gmail (mot de passe d'application), Brevo ou autre.

## Tests à faire (recette)
- Coupure d'internet : les messages restent en file et partent au retour.
- Client sans WhatsApp : bascule SMS puis e-mail.
- Langue du client respectée sur tous les canaux.
- Aucun doublon d'envoi après un redémarrage du serveur (clé d'idempotence `CorrelationId`).

## Canal SMS — Africa's Talking (J3)

- Configuration (User Secrets uniquement) : `Sms:Username` (`sandbox` en test), `Sms:ApiKey`, `Sms:SenderId` (facultatif, en production), `Sms:WebhookToken` (accusés de réception).
- Sans `Sms:ApiKey`, le canal SMS reste factice (logs uniquement) : rien ne casse chez les autres développeurs.
- Codes Africa's Talking : 100/101/102 = accepté ; 402, 403, 404, 406, 407, 409 = échec définitif (bascule vers le canal de secours) ; autres = nouvelle tentative (1, 5, 30 min).
- Accusés de réception : `POST /api/webhooks/sms/africastalking?token=...` (public, protégé par jeton secret + limite de débit). `Success` → Delivered ; `Failed`, `Rejected`, `AbsentSubscriber`, `Expired` → Failed.
