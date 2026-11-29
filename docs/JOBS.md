# Tâches planifiées (Hangfire) — Dev 5

Visibles sur `/hangfire` → *Recurring jobs*. Heures dans le fuseau `Jobs:TimeZone` (Africa/Douala par défaut).
Actives seulement avec le moteur réel (`Notifications:UseFake = false`).

| Id | Classe | Quand | Rôle |
|---|---|---|---|
| `notifications-outbox` | OutboxProcessor | chaque minute | Envoie les messages en file (nouvelles tentatives, canal de secours) |
| `orders-ready-notices` | PickupReminderJob | toutes les 5 min | « Votre commande est prête » (commandes à retirer en agence) |
| `orders-pickup-reminders` | PickupReminderJob | 9 h | Rappels J-2, J-1, jour J avant la fin de la garde gratuite (7 jours) |
| `orders-abandoned` | AbandonedOrdersJob | 10 h | Relances J+14, J+30, dernier avis J+60 (date limite J+90) — RG-06 |
| `stock-low-daily` | LowStockJob | 8 h | Rappel aux managers des produits encore sous le seuil |
| `equipment-maintenance` | EquipmentMaintenanceJob | 8 h 15 | Alerte les managers des entretiens dus dans les 3 jours ou en retard |
| `customers-inactive` | InactiveCustomersJob | lundi 10 h | « Vous nous manquez » aux clients sans visite depuis 60 jours (consentement marketing requis, 1 fois par trimestre max.) |

Alerte stock immédiate : envoyée par `StockService` dès qu'un mouvement fait passer un produit sous son seuil ou à zéro.

## Principes

- Les tâches **lisent** les commandes de Dev 2 (lecture seule) : un événement perdu ne fait jamais perdre un message.
- Chaque message a un `CorrelationId` (`order:{id}:ready`, `order:{id}:pickup-reminder:J-1`, `order:{id}:abandoned:30`...) : relancer une tâche ne renvoie jamais un message déjà parti. Les gestionnaires d'événements (quand ils existeront) utiliseront les mêmes identifiants.
- Si la tâche n'a pas tourné pendant plusieurs jours, le client reçoit une seule relance (la plus récente), pas toutes d'un coup.

## Réglages (section `Jobs`, tous facultatifs)

`TimeZone`, `BranchName`, `OpeningHours`, `DefaultCountryCode` (237), `FreeStorageDays` (7), `PickupReminderDaysLeft` ([2,1,0]), `AbandonmentReminderDays` ([14,30]), `AbandonmentFinalNoticeDay` (60), `AbandonmentDeadlineDays` (90).

## À brancher ensuite

- Préférences de contact réelles (canaux refusés) : `IContactPreferenceProvider` à partir de `ContactPreference` (Dev 2).
- Messages sur les autres changements de statut et les paiements : dès que les événements `OrderStatusChanged` / `PaymentReceived` sont publiés.
- Notifications en temps réel dans l'application (SignalR, `NotificationsHub`).
