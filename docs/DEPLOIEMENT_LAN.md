# Déploiement multi-postes sur réseau local (MySQL 8.0 partagé, sans Docker)

Objectif : un **Poste Principal** Windows héberge la base partagée **MySQL 8.0** et le moteur `NyangoPress.Api` ; tous les postes du personnel exécutent **NyangoPress Desktop** (`NyangoPress.Desktop.exe`) et partagent les données, les documents PDF/QR et les notifications en temps réel.

## 1. Le Poste Principal (Serveur local du pressing)
- Windows 10/11, 8 à 16 Go de RAM, SSD.
- **IP fixe** sur le réseau local (réservation DHCP routeur) : ex. `192.168.1.10`.
- **MySQL Server 8.0** installé nativement sous Windows (zéro Docker requis).
  - Si le service Windows `MySQL80` tourne déjà : configurez l'utilisateur `'nyango'@'%'` et la base `nyangopress`.
  - Si aucun service n'écoute sur `3306`, **NyangoPress Desktop** initialise et démarre automatiquement une instance locale partagée `mysqld.exe` (`%LocalAppData%\NyangoPress\mysql-data`, `--port=3306 --bind-address=0.0.0.0`).
- Pare-feu Windows : autoriser le port **5059** (`NyangoPress.Api`) sur le réseau privé/local (et **3306** uniquement si un outil d'administration LAN y accède).

## 2. Installation via l'installateur Windows (`NyangoPress-Setup-win-x64.exe`)
1. Générer l'installateur autonome :
   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
   ```
   Produit `dist\NyangoPress-Setup-win-x64.exe` et `dist\NyangoPress-Desktop-win-x64.zip`.
2. Exécuter `NyangoPress-Setup-win-x64.exe` sur le **Poste Principal** :
   - Sélectionner **Poste Principal Complet (Desktop + Moteur API + MySQL partagé)**.
   - Renseigner la chaîne MySQL (`Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=...;AllowUserVariables=True;`) et cliquer **Tester MySQL** (crée automatiquement la base `nyangopress` si absente).
   - Configurer le relais SMTP (e-mail réel) si souhaité.
   - Cliquer **Installer NyangoPress Desktop** → installe l'application dans `%LocalAppData%\NyangoPress`, crée les raccourcis Bureau & Menu Démarrer et enregistre le désinstallateur Windows (*Applications installées*).
3. Lancer **NyangoPress Desktop** depuis le Bureau : MySQL local et `NyangoPress.Api` démarrent automatiquement.

## 3. Postes du personnel (Caisse, Atelier, Rangement, Manager)
1. Exécuter `NyangoPress-Setup-win-x64.exe` sur chaque PC Windows du pressing en mode **Poste Client Réseau Local**.
2. Saisir l'URL du Poste Principal (ex. `http://192.168.1.10:5059`).
3. Vérifier la pastille verte **API connectée** dans la barre supérieure et dans **Atelier & Poste (`/atelier`)**.

## 4. Lien de suivi livraison client (`/track/{token}`)
- Le logiciel Desktop est **exclusivement réservé au personnel**.
- Pour les commandes avec livraison ou retrait, les notifications (WhatsApp, SMS, E-mail) intègrent un lien unique `/track/{token}` affichant la position GPS du livreur en direct sur carte.
- Dès que le retrait est validé ou la livraison confirmée par code OTP, le lien **expire automatiquement (`HTTP 410 Gone`)** et aucune donnée client n'est plus exposée.

## 5. Sauvegarde quotidienne MySQL 8.0
Planifier une tâche Windows quotidienne :
```powershell
& "C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqldump.exe" -h 127.0.0.1 -P 3306 -u nyango -pNyangoPress2026! --single-transaction nyangopress > "D:\Backups\nyangopress_$(Get-Date -Format yyyyMMdd).sql"
```
En cas de coupure internet, tout le réseau local continue de fonctionner normalement ; les messages WhatsApp/SMS/E-mail restent stockés dans la table MySQL `notification_messages` (Outbox) et repartent automatiquement au retour de la connexion.
