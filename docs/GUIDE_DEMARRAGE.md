# Guide d'installation et de test en local (après `git pull`) — NyangoPress Desktop 2.0

> Ce guide explique exactement comment chaque membre de l'équipe doit récupérer, installer et tester **NyangoPress Desktop 2.0** (100 % Bureau Windows natif WPF + MySQL 8.0 partagée, zéro serveur Web, zéro Docker) sur son propre PC.

---

## 1. Prérequis sur le PC du membre (une seule fois)

| Outil | Rôle | Vérification dans PowerShell |
|---|---|---|
| **Windows 10 / 11 (x64)** | Exécution native WPF | `winver` |
| **.NET 10 SDK (x64)** | Compiler & lancer le projet | `dotnet --version` (doit afficher `10.0.x`) |
| **MySQL Server 8.0** (natif Windows) | Base de données locale partagée (uniquement si le PC héberge sa propre base ; inutile en mode Client LAN) | `Test-Path "C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqld.exe"` |
| **Git** | Récupérer le dépôt | `git --version` |

> **Important :** aucun Docker, aucun navigateur, aucun serveur API séparé et aucun WebView2 ne sont requis.

---

## 2. Récupérer la dernière version du dépôt (`git pull`)

Si le dépôt est déjà cloné sur le PC :
```powershell
cd chemin\vers\NyangoPress
git fetch --all --prune
git switch main
git pull --ff-only origin main
```

S'il s'agit d'un premier clonage :
```powershell
git clone https://github.com/DeboraQueen237/NyangoPress.git
cd NyangoPress
```

> Si le membre avait installé une ancienne version (avec l'ancien dossier `Api/`), supprimer d'abord les anciens fichiers locaux :
> ```powershell
> Remove-Item "$env:LOCALAPPDATA\NyangoPress\Api","$env:LOCALAPPDATA\NyangoPress\desktop-config.json" -Recurse -Force -ErrorAction SilentlyContinue
> ```

---

## 3. Lancer et tester en local — 3 options au choix

### Option A — Lancement immédiat développeur (le plus rapide : 1 commande)
```powershell
dotnet run --project src/NyangoPress.Desktop
```
Que se passe-t-il automatiquement au démarrage ?
1. Si MySQL 8.0 écoute déjà sur `127.0.0.1:3306` (service `MySQL80`), l'application s'y connecte immédiatement.
2. Sinon, `LocalMySqlSupervisor` initialise et démarre automatiquement une instance MySQL 8.0 locale partagée (`%LocalAppData%\NyangoPress\mysql-data`, port `3306`, utilisateur `nyango` / `NyangoPress2026!`, base `nyangopress`).
3. Les migrations EF Core 10 (`InitialMySql`) et les données de démonstration (personnel, 14 vêtements illustrés, tarifs, clients, commandes, portants, stocks, fiches détachage, 108 modèles de notifications) sont chargées automatiquement.
4. L'écran de connexion **Royal Atelier** s'affiche en quelques secondes.

> **Si MySQL 8.0 est déjà installé en service Windows avec un autre mot de passe root :**
> Créez l'utilisateur partagé une fois dans MySQL :
> ```sql
> CREATE DATABASE IF NOT EXISTS nyangopress CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
> CREATE USER IF NOT EXISTS 'nyango'@'localhost' IDENTIFIED BY 'NyangoPress2026!';
> CREATE USER IF NOT EXISTS 'nyango'@'%' IDENTIFIED BY 'NyangoPress2026!';
> GRANT ALL PRIVILEGES ON nyangopress.* TO 'nyango'@'localhost';
> GRANT ALL PRIVILEGES ON nyangopress.* TO 'nyango'@'%';
> FLUSH PRIVILEGES;
> ```
> Ou modifiez directement la chaîne MySQL dans l'écran de démarrage ou dans **Paramètres & MySQL**.

### Option B — Installer comme un vrai logiciel Windows (raccourci Bureau + Menu Démarrer)
```powershell
powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
```
Puis double-cliquer sur **`dist\NyangoPress-Setup-win-x64.exe`** :
- Choisir **Poste Principal** (sur un PC autonome ou le PC serveur du pressing).
- Cliquer **Tester MySQL** → **Installer maintenant** → **Terminer** (lance l'application et crée l'icône sur le Bureau + le désinstallateur Windows).

### Option C — Travailler à plusieurs sur la même base MySQL (Réseau Local / LAN)
1. Un seul membre lance le **Poste Principal** (IP locale ex. `192.168.1.10`, pare-feu Windows ouvert sur le port TCP `3306` en réseau privé).
2. Les autres membres choisissent **Poste Client Réseau Local** dans l'installateur (ou dans **Paramètres & MySQL**), sans même avoir besoin d'installer MySQL sur leur PC, et indiquent :
   ```text
   Server=192.168.1.10;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;
   ```

---

## 4. Comptes de test prêts à l'emploi

Sur l'écran de connexion, utilisez soit le formulaire (pré-rempli) soit les **5 boutons d'accès rapide** :
- **Admin** : `admin@nyangopress.cm` / `RoyalAtelier#2026` (ou bouton `👑 Admin (Direction)`)
- **Manager** : `claire.manager@nyangopress.cm` / `NyangoPress@2026` (bouton `📊 Manager Atelier`)
- **Caisse** : `debora.caisse@nyangopress.cm` / `NyangoPress@2026` (bouton `🧾 Caisse / Comptoir`)
- **Opérateur Atelier** : `atelier@nyangopress.cm` / `NyangoPress@2026` (bouton `⚙️ Opérateur Atelier`)
- **Livreur** : `moussa.livreur@nyangopress.cm` / `NyangoPress@2026` (bouton `🚚 Livreur / Tournée GPS`)

---

## 5. Exécuter les tests automatisés en local

```powershell
dotnet format NyangoPress.slnx --verify-no-changes
dotnet build NyangoPress.slnx --configuration Release
dotnet test NyangoPress.slnx --no-build --configuration Release
```
Attendu : **0 avertissement, 0 erreur, 211 tests réussis** (205 unitaires + 6 intégration Desktop directe).

Pour les scénarios détaillés de test manuel (dépôt caisse, 3 PDF QR, ajout vêtement avec photo, rangement sur cintres, livraison GPS/OTP expirant, stocks et notifications), consultez [docs/GUIDE_UTILISATION_ET_TESTS.md](GUIDE_UTILISATION_ET_TESTS.md).
