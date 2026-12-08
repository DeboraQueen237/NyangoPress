# Guide Complet d'Installation, d'Utilisation et de Tests — NyangoPress Desktop

> **Version Desktop Pro · Base partagée locale MySQL 8.0 (zéro Docker) · Charte Royal Atelier**
> Logiciel **exclusivement dédié au pressing et à son personnel** (`NyangoPress.Desktop.exe`).

---

## 1. Architecture et nouveautés majeures

- **100 % Application de bureau native Windows (`NyangoPress.Desktop.exe`)** :
  - Fenêtre native WPF avec icône de marque, barre d'état temps réel (statut API, rôle actif, raccourcis), icône zone de notification Windows (System Tray) et alertes sonores + toasts Windows sur chaque événement SignalR.
  - **Supervision automatique intégrée** : au lancement sur le Poste Principal, `NyangoPress.Desktop` vérifie MySQL 8.0 sur le port `3306` (et démarre automatiquement une instance locale partagée `mysqld.exe` dans `%LocalAppData%\NyangoPress\mysql-data` si aucun serveur n'écoute), puis lance automatiquement `NyangoPress.Api` (`http://localhost:5059`).
  - **Aucune interface web personnel** et **aucun portail client dans le logiciel** : tout le personnel travaille en Desktop.
- **Base de données partagée locale MySQL 8.0 (sans Docker)** :
  - Migration EF Core 10 native `InitialMySql` (`MySql.EntityFrameworkCore 10.0.12`).
  - Partageable en réseau local (`bind-address=0.0.0.0`, `'nyango'@'%'`).
- **Identité visuelle Royal Atelier** :
  - Nouveau logo vectoriel sur mesure (`assets/branding/logo-full.svg`, `logo-icon.svg`, `app.ico`).
  - Palette luxe : **Indigo Royal** (`#14213D`), **Émeraude Satin** (`#0D9488` / `#2DD4BF`) et **Or Champagne** (`#D99B26` / `#F5C156`), en mode clair comme en mode sombre.
- **Documents professionnels formatés avec codes, libellés et QR codes uniques (QuestPDF)** :
  - Chaque commande reçoit automatiquement un **N° Ticket** (`NP-AAAA-NNNN`), un **N° Facture** (`FAC-AAAA-NNNN`), un **N° Reçu** (`REC-AAAA-NNNN`), un **Libellé documentaire unique** et un **QR code vérifiable unique** (`NYP-DOC|...`).
  - 4 documents PDF réels téléchargeables/ouvrables directement sur le bureau :
    1. **Facture / Reçu A4** (`/api/orders/{id}/invoice.pdf`)
    2. **Ticket thermique 80 mm** (`/api/orders/{id}/ticket.pdf`)
    3. **Planche d'étiquettes QR vêtements** (`/api/orders/{id}/tags.pdf`)
    4. **Bon de commande fournisseur A4** (`/api/purchase-orders/{id}/pdf`)
- **Catalogue visuel des vêtements & Rangement interactif sur cintres** :
  - 12 styles illustrés intégrés (`shirt`, `suit`, `trousers`, `dress`, `coat`, `boubou`, `sweater`, `skirt`, `tie`, `duvet`, `curtain`, `carpet`) + **import de photo personnalisée** (`PNG/JPEG/WebP`).
  - Créer un nouveau vêtement dans **Catalogue (`/catalog`)** génère **automatiquement sa grille tarifaire** pour tous les services afin qu'il soit utilisable immédiatement en Caisse et en Dépôt.
  - Écran **Plan de stockage & Rangement (`/storage`)** entièrement refondu : file des vêtements non rangés avec vignette visuelle, bouton **Ranger auto** (attribue le 1er cintre libre et passe automatiquement un vêtement en contrôle qualité au statut **Prêt**), affectation manuelle en 1 clic sur un cintre libre, libération d'un cintre, et **création en lot de portants/cintres**.
- **Suivi livraison en direct pour les clients via lien sécurisé expirant** :
  - Les notifications envoyées aux clients (WhatsApp, SMS, E-mail) incluent un lien individuel `/track/{token}`.
  - La page mobile publique affiche l'état de la commande et le déplacement du livreur **en temps réel sur carte Leaflet** (rafraîchissement toutes les 5 secondes).
  - Dès que la commande est **retirée en boutique** ou **livrée et validée par code OTP**, le lien **expire immédiatement** (`HTTP 410 Gone`, zéro donnée exposée).
- **Notifications automatiques réelles (Outbox MySQL + Hangfire)** :
  - E-mail SMTP réel (`MailKit`), WhatsApp (`Meta Cloud API`), SMS (`Africa's Talking`), In-App temps réel (`SignalR`), et déclenchement manuel ou planifié des rappels de retrait, relances d'abandon, alertes de stock bas et maintenance équipements.

---

## 2. Installation et lancement

### Option A — Installateur Windows autonome (recommandé pour le pressing)
1. Générer l'installateur depuis le dépôt :
   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
   ```
2. Double-cliquer sur `dist\NyangoPress-Setup-win-x64.exe` :
   - **Poste Principal** : installe Desktop + Moteur API, teste/crée la base MySQL 8.0 (`Tester MySQL`), configure le SMTP si besoin, crée les raccourcis Bureau & Menu Démarrer et le désinstallateur Windows.
   - **Poste Client LAN** : installe Desktop pointant vers `http://<IP_POSTE_PRINCIPAL>:5059`.
3. Ouvrir **NyangoPress Desktop** depuis le Bureau.

### Option B — Lancement développeur (sans Docker)
```powershell
# 1. Appliquer la migration initiale MySQL 8.0
dotnet ef database update --project src/NyangoPress.Infrastructure --startup-project src/NyangoPress.Api

# 2. Lancer l'application Desktop (démarre automatiquement MySQL local + API)
dotnet run --project src/NyangoPress.Desktop
```

---

## 3. Comptes de démonstration préchargés

| Rôle | Code | Identifiant | Accès principal |
|---|---|---|---|
| Administrateur | `ADM` | Connexion rapide 1 clic (`ADM`) | Tout + Sécurité, Audit, Paramètres |
| Manager | `MGR` | Connexion rapide 1 clic (`MGR`) | Catalogue, Finances, Stocks, Fournisseurs, Campagnes |
| Caissier | `CAI` | Connexion rapide 1 clic (`CAI`) | Caisse rapide illustrée, Dépôts, Retraits, Clients |
| Opérateur | `OPE` | Connexion rapide 1 clic (`OPE`) | Production Kanban, Scan QR, Rangement sur cintres |
| Livreur | `LIV` | Connexion rapide 1 clic (`LIV`) | Tournées & GPS, validation livraison OTP |

---

## 4. Raccourcis clavier Desktop

| Raccourci | Action |
|---|---|
| `Ctrl + K` | Palette de commandes & recherche instantanée (tickets, clients, écrans) |
| `F2` | Ouvrir la Caisse rapide (`/caisse`) |
| `F3` | Nouveau dépôt guidé (`/orders/new`) |
| `F4` | Production & Scan QR (`/production`) |
| `F5` | Plan de stockage & Rangement (`/storage`) |

---

## 5. Scénarios de tests manuels complets

### Scénario 1 — Ajout d'un nouveau vêtement avec visuel & tarifs automatiques
1. Se connecter en **Manager (`MGR`)** et ouvrir **Catalogue (`/catalog`)**.
2. Cliquer sur **Nouveau vêtement** :
   - Code : `KABA_LUX`, Nom : `Kaba Ngondo Brodé`, Catégorie : `Tenues`, Tarif de base : `3 500 FCFA`.
   - Choisir un style illustré (ex. *Boubou*) **ou** cliquer **Importer une photo personnalisée** (`PNG/JPG/WebP`).
   - Enregistrer.
3. **Résultat attendu** : la carte du vêtement apparaît avec son visuel dans `/catalog`, ses tarifs sont générés pour tous les services, et il est immédiatement sélectionnable avec son image dans **Caisse (`/caisse`)** et **Nouveau dépôt (`/orders/new`)**.

### Scénario 2 — Dépôt, codes uniques, QR code et génération des 3 PDF
1. Ouvrir **Nouveau dépôt (`/orders/new`)** ou **Caisse (`/caisse`)**, choisir un client (ex. *Amina Mbarga*) et ajouter 2 vêtements depuis la galerie visuelle.
2. Valider le dépôt avec un acompte.
3. Sur la fiche commande (`/orders/{id}`), vérifier :
   - **Code Ticket (`NP-...`)**, **Code Facture (`FAC-...`)**, **Code Reçu (`REC-...`)**, **Libellé unique**, **QR code unique (`NYP-DOC|...`)**.
   - Cliquer successivement sur **Facture A4 PDF**, **Ticket 80mm PDF** et **Étiquettes QR** : chaque PDF s'enregistre et s'ouvre directement dans votre lecteur Windows avec le logo Royal Atelier et ses QR codes nets.

### Scénario 3 — Production et rangement complet sur cintres (`/storage`)
1. Ouvrir **Production (`/production`)** et avancer l'article jusqu'à **Contrôle qualité**.
2. Ouvrir **Plan de stockage (`/storage`)** :
   - Tester **Créer des cintres en lot** (ex. Allée `C`, Portant `1`, `5` cintres → crée `C-1-01` à `C-1-05`).
   - Dans la colonne de gauche **Vêtements à ranger**, repérer l'article avec son image de style :
     - Cliquer **Ranger auto** → affecte automatiquement le premier cintre libre et passe l'article au statut **Prêt**.
     - Ou cliquer **Choisir cintre**, puis cliquer sur un cintre vert libre à droite.
   - Sur un cintre occupé, tester **Libérer** → le cintre redevient libre immédiatement.

### Scénario 4 — Lien de suivi livraison en direct & expiration automatique
1. Sur une fiche commande active (`/orders/{id}`), cliquer **Copier lien** sur le bandeau **Lien suivi livraison en direct** (`http://localhost:5059/track/{token}`).
2. Ouvrir ce lien sur un téléphone ou navigateur : la page affiche le statut de la commande et la **carte Leaflet en direct** (avec position du livreur dès qu'une mission est en cours).
3. Retourner dans **NyangoPress Desktop** et valider le **Retrait complet** (ou valider la **Livraison par code OTP** dans l'écran Livreur `/driver`).
4. Actualiser le lien `/track/{token}` :
   - **Résultat attendu** : le bandeau **Lien de suivi expiré** s'affiche immédiatement (API `/api/track/{token}` retourne `HTTP 410 Gone`, zéro information client exposée) et sur la fiche commande le badge passe en vert *Lien de suivi client expiré (commande effectuée et validée)*.

### Scénario 5 — Notifications automatiques & Bons de commande PDF
1. Ouvrir **Campagnes & Relances (`/campaigns`)** :
   - Ajuster l'heure d'envoi quotidien (synchronise dynamiquement Hangfire) et cliquer **Lancer les rappels maintenant**.
   - Vérifier dans **Notifications (`/notifications`)** la mise en file et le statut d'envoi.
2. Ouvrir **Fournisseurs (`/suppliers`)**, onglet **Bons de Commande**, et cliquer sur **PDF** pour télécharger le bon de commande formaté avec QR code unique.

---

## 6. Configuration des canaux réels (E-mail SMTP, WhatsApp, SMS)

Renseignez vos clés dans `appsettings.Production.json` (ou via `dotnet user-secrets` en développement) :

```powershell
# E-mail SMTP réel (Gmail App Password, Brevo, OVH, Office 365...)
dotnet user-secrets set "Smtp:Host" "smtp.gmail.com" --project src/NyangoPress.Api
dotnet user-secrets set "Smtp:Port" "587" --project src/NyangoPress.Api
dotnet user-secrets set "Smtp:Username" "votre-pressing@gmail.com" --project src/NyangoPress.Api
dotnet user-secrets set "Smtp:Password" "MOT_DE_PASSE_APPLICATION" --project src/NyangoPress.Api
dotnet user-secrets set "Smtp:UseStartTls" "true" --project src/NyangoPress.Api

# WhatsApp Meta Cloud API
dotnet user-secrets set "WhatsApp:PhoneNumberId" "VOTRE_PHONE_NUMBER_ID" --project src/NyangoPress.Api
dotnet user-secrets set "WhatsApp:AccessToken" "VOTRE_TOKEN_META" --project src/NyangoPress.Api

# SMS Africa's Talking
dotnet user-secrets set "Sms:Username" "VOTRE_USERNAME" --project src/NyangoPress.Api
dotnet user-secrets set "Sms:ApiKey" "VOTRE_API_KEY" --project src/NyangoPress.Api
```

---

## 7. Suite de tests automatisés

```powershell
dotnet format NyangoPress.slnx --verify-no-changes
dotnet build NyangoPress.slnx --configuration Release
dotnet test NyangoPress.slnx --no-build --configuration Release
```
Couverture vérifiée : **213 tests** (**197 tests unitaires** + **16 tests d'intégration end-to-end**, incluant création vêtement illustré + tarifs automatiques, codes/QR/PDF A4 & 80mm & étiquettes, rangement sur cintres en lot/auto/libération, relances automatiques et expiration `410 Gone` du lien de suivi).
