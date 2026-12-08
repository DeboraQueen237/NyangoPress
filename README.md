<p align="center">
  <img src="assets/branding/logo-full.png" alt="NyangoPress" width="480">
</p>

<p align="center"><b>Suite logicielle Desktop de gestion de pressing haute couture</b><br>
100 % Desktop Windows · Base partagée locale MySQL 8.0 (sans Docker) · Documents PDF/QR uniques · Rangement sur cintres illustré · Notifications automatiques &amp; suivi livraison expirant en direct</p>

<p align="center">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-10-14213D">
  <img alt="C#" src="https://img.shields.io/badge/C%23-14-0D9488">
  <img alt="MySQL" src="https://img.shields.io/badge/MySQL-8.0%20Partag%C3%A9e-0D9488">
  <img alt="Desktop" src="https://img.shields.io/badge/Windows-Desktop%20WPF-D99B26">
  <img alt="Langues" src="https://img.shields.io/badge/langues-FR%20%7C%20EN-14213D">
</p>

---

## Sommaire
1. [Présentation](#1-présentation)
2. [Fonctionnalités](#2-fonctionnalités)
3. [Pile technique](#3-pile-technique)
4. [Architecture](#4-architecture)
5. [Démarrage rapide](#5-démarrage-rapide)
6. [Structure du dépôt](#6-structure-du-dépôt)
7. [Rôles utilisateurs](#7-rôles-utilisateurs)
8. [Documentation](#8-documentation)
9. [Équipe et organisation](#9-équipe-et-organisation)
10. [Feuille de route](#10-feuille-de-route)
11. [Licence](#11-licence)

## 1. Présentation

**NyangoPress** gère tout le cycle de vie d'une commande de pressing : dépôt, inspection avec photos, traitement article par article, contrôle qualité, rangement, retrait ou livraison, paiement, fidélité.
Chaque vêtement possède un **QR code** ; le client est prévenu **automatiquement** à chaque étape par WhatsApp, SMS ou e-mail, reçoit des **rappels** avant la date de retrait et des **relances** s'il ne vient pas.
Toute l'équipe travaille sur **la même base de données**, hébergée sur un PC principal du réseau local.

> Projet universitaire et commercial, réalisé par une équipe de 5 développeurs.

## 2. Fonctionnalités

| Domaine | Points forts |
|---|---|
| **Commandes** | Dépôt guidé, photos d'état, QR par article, file de production (kanban), plan de stockage, signature de retrait |
| **Clients** | Recherche instantanée, préférences de canal et de langue, historique, clients professionnels (facturation mensuelle) |
| **Paiements et documents** | Acompte, partiel, mobile money, tickets 80 mm, reçus et factures PDF, impression, envoi automatique |
| **Notifications** | WhatsApp, SMS, e-mail, in-app ; suivi d'avancement, rappels, relances d'abandon, alertes de stock ; file fiable avec reprise |
| **Livraison** | Collecte et livraison à domicile, tournées, application livreur, suivi GPS en temps réel, code de remise |
| **Fidélité** | Points, **NyangoJetons**, paliers Bronze à Platine, récompenses, parrainage |
| **Stocks et achats** | Produits, seuils, inventaire, fournisseurs, bons de commande envoyés automatiquement, équipements et maintenance |
| **Pilotage** | Tableau de bord avec filtres, rapports financiers et de ventes, performance des employés, exports Excel et PDF, imports |
| **Sécurité** | Mots de passe hachés et salés, 2FA Google Authenticator, rôles stricts, audit complet, limitation de débit |
| **Multilingue** | Français et anglais partout : interface, PDF, notifications |
| **Innovations** | Articles non réclamés et enchères, assistant détachage, prévision d'affluence, relance des clients inactifs, PWA |

La liste complète et priorisée (P0, P1, P2) est dans le [cahier des charges](NyangoPress_Cahier_des_Charges.pdf).

## 3. Pile technique

C# 14 · .NET 10 · WPF + BlazorWebView (`NyangoPress.Desktop`) · MudBlazor 9 · ASP.NET Core Minimal API · EF Core 10 + **MySQL 8.0 partagée en local (sans Docker)** · SignalR · Hangfire + Outbox MySQL · QuestPDF · ClosedXML · QRCoder · MailKit · Serilog · FluentValidation · xUnit · GitHub Actions

## 4. Architecture

Application **exclusivement réservée au pressing et à son personnel** (zéro interface web personnel, zéro portail client dans le logiciel Desktop). Les clients reçoivent des **notifications automatiques** (WhatsApp, SMS, e-mail) contenant un **lien de suivi en direct sur carte (`/track/{token}`)** qui **expire automatiquement (`410 Gone`)** dès que la commande est livrée/retirée et validée.

Monolithe modulaire en couches : `Domain` → `Application` → `Infrastructure` → `Api` + `UI` → `Desktop` / `Setup`.
Les diagrammes sont dans [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

```mermaid
flowchart LR
  subgraph LAN["Réseau local du pressing (sans Docker)"]
    PC["Poste Principal<br/>NyangoPress Desktop + API + MySQL 8.0 partagée"]
    C1["Poste Caisse (Desktop)"] --> PC
    C2["Poste Atelier & Rangement (Desktop)"] --> PC
    C3["Poste Manager (Desktop)"] --> PC
  end
  PC -->|WhatsApp, SMS, E-mail + lien expirant| CL["Clients"]
  CL -->|Carte livraison en direct /track/{token} (expire à validation)| PC
```

## 5. Démarrage rapide (sans Docker)

**Prérequis :** Windows 10/11, .NET 10 SDK, MySQL Server 8.0 installé en local (service Windows ou instance locale lancée automatiquement par `NyangoPress.Desktop`).
Le guide complet pas à pas est dans [docs/GUIDE_UTILISATION_ET_TESTS.md](docs/GUIDE_UTILISATION_ET_TESTS.md).

```powershell
git clone https://github.com/DeboraQueen237/NyangoPress.git
cd NyangoPress

# 1. Configurer la chaîne MySQL locale partagée (une fois)
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;" --project src/NyangoPress.Api

# 2. Appliquer la migration initiale MySQL
dotnet ef database update --project src/NyangoPress.Infrastructure --startup-project src/NyangoPress.Api

# 3. Lancer l'application Desktop (démarre automatiquement MySQL local & NyangoPress.Api)
dotnet run --project src/NyangoPress.Desktop
```

Pour générer l'installateur graphique Windows autonome (`dist/NyangoPress-Setup-win-x64.exe`) :
```powershell
powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
```

L'application **NyangoPress Desktop** (`NyangoPress.Desktop.exe`) supervise automatiquement le serveur MySQL 8.0 partagé local (`0.0.0.0:3306`, dossier `%LocalAppData%\NyangoPress\mysql-data` si le port 3306 est libre) ainsi que le moteur `NyangoPress.Api` (`http://localhost:5059`).

## 6. Structure du dépôt

```
NyangoPress/
├─ src/
│  ├─ NyangoPress.Domain          Entités et règles métier (codes/QR uniques, liens expirants, vêtements)
│  ├─ NyangoPress.Application     Cas d'usage, interfaces, validateurs
│  ├─ NyangoPress.Infrastructure  EF Core MySQL 8.0, QuestPDF (factures/tickets/étiquettes/BC), MailKit, Outbox
│  ├─ NyangoPress.Shared          Contrats partagés API et UI
│  ├─ NyangoPress.Api             Moteur backend, SignalR, Hangfire Outbox, suivi carte /track/{token}
│  ├─ NyangoPress.UI              Composants et écrans métier (MudBlazor 9, 12 styles de vêtements SVG)
│  ├─ NyangoPress.Desktop         Application de bureau Windows native (WPF + Tray + superviseur MySQL/API)
│  └─ NyangoPress.Setup           Installateur et désinstallateur Windows GUI (Test MySQL 8.0 + SMTP)
├─ installer/                     Scripts d'empaquetage (build-setup.ps1, NyangoPress.iss)
├─ tests/                         213 tests automatisés (197 unitaires + 16 intégration)
├─ docs/                          Documentation et guide complet d'utilisation & tests
├─ assets/branding/               Nouveau logo Royal Atelier (SVG, PNG) et icône app.ico
└─ .github/                       CI GitHub Actions (windows-latest)
```

## 7. Rôles utilisateurs (100 % personnel du pressing)

| Rôle | Accès |
|---|---|
| Administrateur (`ADM`) | Tout, sécurité, audit, paramètres, sauvegardes |
| Manager (`MGR`) | Catalogue visuel, employés, finances, stocks, fournisseurs, rapports, campagnes |
| Caissier (`CAI`) | Caisse rapide illustrée, dépôts, retraits, encaissements, PDF/QR, clients |
| Opérateur (`OPE`) | File de production Kanban, scan QR, plan de rangement sur cintres |
| Livreur (`LIV`) | Missions de livraison, suivi GPS en temps réel, validation OTP (expire le lien client) |

## 8. Documentation

| Document | Contenu |
|---|---|
| [docs/GUIDE_UTILISATION_ET_TESTS.md](docs/GUIDE_UTILISATION_ET_TESTS.md) | **Guide complet** : installation, lancement, scénarios manuels, PDF/QR, rangement, suivi expirant |
| [docs/DEPLOIEMENT_LAN.md](docs/DEPLOIEMENT_LAN.md) | Déploiement multi-postes sur réseau local avec MySQL 8.0 partagé (sans Docker) |
| [docs/GUIDE_DEMARRAGE.md](docs/GUIDE_DEMARRAGE.md) | Mise en route développeur pas à pas |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Architecture et diagrammes |
| [docs/NOTIFICATIONS.md](docs/NOTIFICATIONS.md) | Configuration SMTP, WhatsApp Meta Cloud API et SMS Africa's Talking |
| [docs/SECURITE.md](docs/SECURITE.md) | Sécurité et matrice de rôles |

## 9. Équipe et organisation

| Dév | Rôle | Modules |
|---|---|---|
| Dev 1 | Lead technique, sécurité | Authentification, employés, audit, paramètres |
| Dev 2 | Cœur métier | Clients, commandes, production, livraison, enchères |
| Dev 3 | Finance et documents | Catalogue, paiements, PDF, fidélité, rapports |
| Dev 4 | Interface | Design system, multilingue, écrans signature, portail |
| Dev 5 | Notifications et logistique | Notifications, stocks, fournisseurs, tâches planifiées |

Remplacez ce tableau par les noms et profils GitHub de l'équipe.

## 10. Feuille de route

- [ ] **J1** Fondations, CI, design system, contrats
- [ ] **J2** Authentification, clients, catalogue, moteur de notification
- [ ] **J3** Commandes complètes, paiements, tickets PDF
- [ ] **J4** Production, notifications d'étapes, rappels, tableau de bord (fin des P0)
- [ ] **J5** Livraison, fidélité, 2FA, rapports, inventaire
- [ ] **J6** Finitions, enchères, innovations, i18n complet (gel des fonctionnalités)
- [ ] **J7** Stabilisation et version 1.0

## 11. Licence

À définir par l'équipe (projet universitaire et commercial). Tant qu'aucune licence n'est choisie, tous droits réservés.
