# Déploiement multi-postes sur réseau local (100 % Pur Desktop + MySQL 8.0 partagé, sans Docker)

Objectif : un **Poste Principal** Windows héberge la base de données **MySQL 8.0 partagée** ; tous les postes du personnel (Caisse, Atelier, Rangement, Livraison, Manager) exécutent directement l'application Windows native **NyangoPress Desktop** (`NyangoPress.Desktop.exe`) connectée directement à MySQL 8.0 (**zéro serveur Web, zéro API HTTP, zéro navigateur, zéro Docker**).

## 1. Le Poste Principal (Base MySQL 8.0 partagée du pressing)
- Windows 10/11, 8 à 16 Go de RAM, SSD.
- **IP fixe** sur le réseau local (réservation DHCP routeur) : ex. `192.168.1.10`.
- **MySQL Server 8.0** installé nativement sous Windows (zéro Docker requis) :
  - Si le service Windows `MySQL80` tourne déjà : assurez-vous que l'utilisateur `'nyango'@'%'` a les droits sur la base `nyangopress`.
  - Si aucun service n'écoute sur `3306`, **NyangoPress Desktop** initialise et démarre automatiquement une instance locale partagée `mysqld.exe` (`%LocalAppData%\NyangoPress\mysql-data`, `--port=3306 --bind-address=0.0.0.0`) accessible sur le réseau local.
- Pare-feu Windows : autoriser le port **3306** (MySQL) uniquement sur le réseau privé/local du pressing.

## 2. Installation via l'installateur Windows (`NyangoPress-Setup-win-x64.exe`)
1. Générer l'installateur autonome :
   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
   ```
   Produit `dist\NyangoPress-Setup-win-x64.exe` et `dist\NyangoPress-Desktop-win-x64.zip`.
2. Exécuter `NyangoPress-Setup-win-x64.exe` sur le **Poste Principal** :
   - Sélectionner **Poste Principal (Desktop + Démarrage auto MySQL 8.0 local partagé)**.
   - Renseigner la chaîne MySQL (`Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=...;AllowUserVariables=True;`) et cliquer **Tester MySQL** (crée automatiquement la base `nyangopress` si absente).
   - Configurer le relais SMTP (e-mail réel) si souhaité.
   - Cliquer **Installer maintenant** → installe l'application dans `%LocalAppData%\NyangoPress\Desktop`, crée les raccourcis Bureau & Menu Démarrer et enregistre le désinstallateur Windows (*Applications installées*).
3. Lancer **NyangoPress Desktop** depuis le Bureau : MySQL 8.0 local partagé, les migrations EF Core et les données de démarrage sont initialisés automatiquement.

## 3. Postes du personnel (Caisse, Atelier, Rangement, Manager, Livraison)
1. Exécuter `NyangoPress-Setup-win-x64.exe` sur chaque PC Windows du pressing en mode **Poste Client Réseau Local**.
2. Saisir l'adresse IP du Poste Principal dans la chaîne MySQL :
   ```text
   Server=192.168.1.10;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;
   ```
3. Cliquer **Tester MySQL**, installer et lancer : la pastille verte **MySQL 8.0 connecté** s'affiche dans la barre d'état en bas de l'application.

## 4. Suivi livraison client par notifications & lien GPS expirant
- Le logiciel Desktop est **exclusivement réservé au personnel du pressing** (aucun portail web client).
- Lors du départ en livraison (`EnRoute`), les notifications automatiques (WhatsApp, SMS, E-mail) transmettent au client le code OTP de remise et un **lien direct de suivi GPS OpenStreetMap** (coordonnées temps réel du livreur + référence unique).
- Dès que le retrait en boutique est validé ou la livraison confirmée par code OTP, le jeton de suivi **expire automatiquement** (`IsTrackingExpired = true`).

## 5. Sauvegarde MySQL 8.0 en 1 clic
Depuis **Paramètres & MySQL**, le bouton **Sauvegarder SQL (mysqldump)** génère une sauvegarde complète `.sql` datée de la base `nyangopress`. En ligne de commande :
```powershell
& "C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqldump.exe" -h 127.0.0.1 -P 3306 -u nyango -pNyangoPress2026! --single-transaction nyangopress > "D:\Backups\nyangopress_$(Get-Date -Format yyyyMMdd).sql"
```
En cas de coupure internet, tout le réseau local du pressing continue de fonctionner normalement ; les messages WhatsApp/SMS/E-mail restent stockés dans la table MySQL `notification_messages` (Outbox) et repartent automatiquement au retour de la connexion.
