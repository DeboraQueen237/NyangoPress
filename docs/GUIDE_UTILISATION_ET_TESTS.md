# Guide Complet d'Installation, d'Utilisation et de Tests — NyangoPress Desktop 2.0

> **100 % Bureau Windows Natif (WPF C# 14 / .NET 10) · Base partagée MySQL 8.0 (Zéro Web · Zéro API HTTP · Zéro Docker) · Charte Royal Atelier**
> Logiciel **exclusivement réservé au pressing et à son personnel** (`NyangoPress.Desktop.exe`).

---

## 1. Architecture 100 % Pur Desktop

- **Application Windows native (`NyangoPress.Desktop.exe`)** :
  - Interface WPF native avec charte luxe **Royal Atelier** (Indigo Royal `#14213D`, Émeraude Satin `#0D9488`, Or Champagne `#D99B26`), bascule instantanée **Mode Clair / Mode Sombre** (`Ctrl+D`), barre d'état MySQL 8.0 en direct, icône dans la zone de notification Windows (System Tray) et toasts natifs.
  - **Zéro composant Web** : aucun serveur HTTP, aucun Blazor, aucun WebView2, aucun SignalR, aucun Docker.
  - **Connexion directe MySQL 8.0 partagée** : sur le Poste Principal, `NyangoPress.Desktop` détecte MySQL 8.0 sur le port `3306` (ou démarre automatiquement une instance locale partagée `mysqld.exe` sur `0.0.0.0:3306` dans `%LocalAppData%\NyangoPress\mysql-data`), applique les migrations EF Core 10 et charge les données de démarrage.
- **Documents PDF & QR codes uniques (QuestPDF + QRCoder)** :
  - Chaque commande reçoit automatiquement un **N° Ticket (`NP-...`)**, un **N° Facture (`FAC-...`)**, un **N° Reçu (`REC-...`)**, un **Libellé documentaire unique** et un **QR code unique vérifiable (`NYP-DOC|...`)**.
  - 4 PDF réels générés et ouverts directement depuis le bureau :
    1. **Facture / Reçu A4** (logo Royal Atelier + QR code unique)
    2. **Ticket thermique 80 mm** (format caisse + QR code unique)
    3. **Planche d'étiquettes QR vêtements** (un QR individuel par pièce)
    4. **Bon de commande fournisseur A4** (QR unique + tableau articles)
- **Catalogue visuel & Rangement interactif sur portants** :
  - 12 illustrations PNG haute définition embarquées (`shirt`, `suit`, `trousers`, `dress`, `coat`, `boubou`, `sweater`, `skirt`, `tie`, `duvet`, `curtain`, `carpet`) + **import de photo personnalisée depuis le PC (`PNG/JPG/WebP`)**.
  - L'ajout d'un nouveau vêtement génère **automatiquement ses tarifs** pour toutes les prestations afin qu'il apparaisse immédiatement en Caisse.
  - Écran **Rangement & Portants (`F5`)** : 4 KPIs, file de vêtements à ranger avec vignettes, bouton **⚡ Auto** (assigne le 1er cintre libre et passe automatiquement un vêtement en contrôle qualité au statut **Prêt**), affectation manuelle sur cintre libre (vert), libération d'un cintre occupé (ambre), et **générateur de portants en masse**.
- **Suivi livraison client par notifications & lien GPS expirant** :
  - Aucune interface client dans le logiciel (réservé 100 % au personnel).
  - Lors de la mise en livraison (`EnRoute`), le moteur de notifications envoie au client son code OTP et un **lien direct OpenStreetMap** basé sur la position GPS du livreur.
  - Dès que le retrait est validé ou la livraison confirmée par **code OTP**, le jeton de suivi **expire automatiquement** (`IsTrackingExpired = true`).

---

## 2. Installation et lancement

### Option A — Installateur Windows autonome (`NyangoPress-Setup-win-x64.exe`)
1. Générer l'installateur depuis le dépôt :
   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
   ```
2. Double-cliquer sur `dist\NyangoPress-Setup-win-x64.exe` :
   - **Poste Principal** : installe `NyangoPress.Desktop` avec démarrage automatique de MySQL 8.0 local partagé, bouton **Tester MySQL**, raccourcis Bureau / Menu Démarrer et désinstallateur Windows.
   - **Poste Client Réseau Local** : indiquez l'IP MySQL du poste principal (`Server=192.168.1.10;Port=3306;...`).
3. Ouvrir **NyangoPress Desktop** depuis l'icône du Bureau.

### Option B — Lancement développeur
```powershell
dotnet run --project src/NyangoPress.Desktop
```

---

## 3. Comptes personnel & Connexion rapide

| Profil | Bouton 1 clic | Identifiant / Mot de passe par défaut |
|---|---|---|
| Administrateur | `👑 Admin (Direction)` | `admin@nyangopress.cm` / `RoyalAtelier#2026` |
| Manager | `📊 Manager Atelier` | `claire.manager@nyangopress.cm` / `NyangoPress@2026` |
| Caissier | `🧾 Caisse / Comptoir` | `debora.caisse@nyangopress.cm` / `NyangoPress@2026` |
| Opérateur Atelier | `⚙️ Opérateur Atelier` | `atelier@nyangopress.cm` / `NyangoPress@2026` |
| Livreur | `🚚 Livreur / Tournée GPS` | `moussa.livreur@nyangopress.cm` / `NyangoPress@2026` |

---

## 4. Raccourcis clavier

| Raccourci | Écran / Action |
|---|---|
| `F2` | Caisse & Nouveau Dépôt visuel |
| `F3` | Commandes, Factures PDF & Retraits |
| `F4` | Fichier Clients & Entreprises B2B |
| `F5` | Rangement & Plan des Portants |
| `F6` | Atelier de Production & Scan QR |
| `Ctrl + D` | Basculer Thème Clair / Sombre Royal Atelier |

---

## 5. Scénarios de tests manuels pas à pas

### Scénario 1 — Ajout d'un vêtement avec visuel / photo & tarifs automatiques
1. Se connecter en **Admin** ou **Manager** et ouvrir **Catalogue & Tarifs**.
2. Cliquer **+ Nouvel habit**, renseigner par ex. Code `KABA_LUX`, Nom `Kaba Ngondo Brodé`, Tarif de base `3500`.
3. Choisir un style illustré (*Boubou / Tenue*) **ou** cliquer **📷 Importer une photo du PC...**.
4. Cliquer **✓ Enregistrer le vêtement & ses tarifs**.
5. **Résultat attendu** : la carte illustrée apparaît dans le catalogue, ses tarifs sont créés dans l'onglet *Grille tarifaire*, et le vêtement est immédiatement cliquable avec son visuel dans **Caisse & Dépôt (`F2`)**.

### Scénario 2 — Dépôt Caisse, codes uniques, QR code & 3 PDF
1. Appuyer sur `F2` (**Caisse & Dépôt**), choisir un client, cliquer sur 2 vêtements dans la galerie visuelle, saisir un acompte et cliquer **ENREGISTRER LA COMMANDE & GÉNÉRER LES CODES QR**.
2. Vérifier le bandeau vert affichant le **Ticket (`NP-...`)**, la **Facture (`FAC-...`)**, le **Reçu (`REC-...`)**, le **Libellé** et le **QR code unique**.
3. Cliquer sur **📄 Facture A4 PDF**, **🧾 Ticket 80mm PDF** et **🏷️ Étiquettes QR PDF** : les 3 PDF s'enregistrent dans `%LocalAppData%\NyangoPress\documents` et s'ouvrent dans votre lecteur PDF Windows.

### Scénario 3 — Production, Scan QR & Rangement sur portants
1. Appuyer sur `F6` (**Production & Scan QR**) : faire avancer les pièces jusqu'à **Contrôle qualité** (via les boutons de ligne ou la barre de scan QR).
2. Appuyer sur `F5` (**Rangement & Portants**) :
   - Tester **+ Générer portants** (ex. Allée `C`, Portant `01`, 10 cintres).
   - Cliquer **⚡ Auto** sur un vêtement à gauche → il est placé sur le 1er cintre libre et passe au statut **Prêt**.
   - Cliquer **Choisir** sur un second vêtement puis cliquer **Affecter ici** sur un cintre vert libre.
   - Cliquer **Libérer cintre** sur un cintre occupé → il repasse immédiatement au vert.

### Scénario 4 — Livraison GPS, lien carte & expiration OTP
1. Créer un dépôt en mode **Livraison à domicile** (`F2`), puis ouvrir **Livraisons & GPS**.
2. Sélectionner la livraison, affecter un livreur, saisir des coordonnées GPS et cliquer **📡 Mettre à jour GPS** puis **🚀 En route (Notifier client)**.
3. Cliquer **🗺️ Ouvrir sur OpenStreetMap** pour visualiser le point GPS.
4. Saisir le **code OTP** affiché et cliquer **✓ Confirmer Livraison** → la livraison passe à *Livré (OTP validé)* et sur l'écran **Commandes (`F3`)** le badge indique *Lien de suivi expiré (commande clôturée)*.

### Scénario 5 — Stocks, Bon de commande PDF, Détachage & Notifications automatiques
1. Ouvrir **Stocks, Achats & Détachage** : effectuer une sortie de stock, créer un bon de commande fournisseur, cliquer **📄 PDF** pour ouvrir le Bon de commande PDF avec QR unique, puis **✓ Réceptionner** (le stock augmente automatiquement).
2. Tester l'onglet **Guide Détachage Interactif** (ex. rechercher `vin` ou `huile`).
3. Ouvrir **Notifications & Rappels** et cliquer **⚡ Lancer rappels & vider l'Outbox maintenant** pour exécuter tous les jobs et visualiser le journal Outbox MySQL.
4. Ouvrir **Paramètres & MySQL** : tester **🔌 Tester MySQL 8.0**, **💾 Sauvegarder SQL (mysqldump)** et la bascule **Mode Sombre** (`Ctrl+D`).

---

## 6. Vérification automatisée (CI & Local)
```powershell
dotnet format NyangoPress.slnx --verify-no-changes
dotnet build NyangoPress.slnx --configuration Release
dotnet test NyangoPress.slnx --no-build --configuration Release
```
Résultat validé : **211 tests réussis** (205 tests unitaires + 6 tests d'intégration Desktop directe), **0 avertissement**, **0 erreur**.
