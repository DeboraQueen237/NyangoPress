<p align="center">
  <img src="assets/branding/logo-full.png" alt="NyangoPress" width="480">
</p>

<p align="center"><b>Suite logicielle 100 % Bureau Windows de gestion de pressing haute couture</b><br>
WPF C# 14 / .NET 10 Natif (Zéro Web · Zéro API HTTP · Zéro Docker) · Base partagée locale MySQL 8.0 · Thème Royal Atelier Clair/Sombre · Documents PDF &amp; QR uniques · Rangement visuel sur cintres · Notifications automatiques &amp; suivi GPS expirant</p>

<p align="center">
  <img alt=".NET" src="https://img.shields.io/badge/.NET-10-14213D">
  <img alt="C#" src="https://img.shields.io/badge/C%23-14-0D9488">
  <img alt="Desktop" src="https://img.shields.io/badge/100%25%20Pur%20Desktop-WPF%20Natif-D99B26">
  <img alt="MySQL" src="https://img.shields.io/badge/MySQL-8.0%20Partag%C3%A9e-0D9488">
  <img alt="Tests" src="https://img.shields.io/badge/Tests-211%20r%C3%A9ussis-15803D">
</p>

---

## Sommaire
1. [Présentation](#1-présentation)
2. [Fonctionnalités clés](#2-fonctionnalités-clés)
3. [Pile technique (100 % Pur Desktop)](#3-pile-technique-100--pur-desktop)
4. [Architecture en couches & Conformité POO C# 14](#4-architecture-en-couches--conformité-poo-c-14)
5. [Démarrage rapide (sans Docker, sans serveur Web)](#5-démarrage-rapide-sans-docker-sans-serveur-web)
6. [Structure du dépôt](#6-structure-du-dépôt)
7. [Rôles du personnel](#7-rôles-du-personnel)
8. [Documentation](#8-documentation)

## 1. Présentation

**NyangoPress Desktop** est une application **100 % bureau Windows native (WPF / C# 14 / .NET 10 LTS)** exclusivement dédiée au pressing et à son personnel. Elle gère l'intégralité du cycle de vie des commandes : dépôt visuel en caisse, génération de codes/libellés/QR codes uniques, impression PDF (Facture A4, Ticket thermique 80 mm, Étiquettes QR, Bon de commande fournisseur), file d'atelier avec scan QR, rangement interactif sur portants/cintres, livraisons avec coordonnées GPS en direct et validation OTP, gestion des stocks, guide de détachage et notifications automatiques (E-mail, WhatsApp, SMS, alertes Windows).

Tous les postes du pressing se connectent **directement à la même base MySQL 8.0 partagée** sur le réseau local — **aucun serveur Web, aucun navigateur, aucun WebView2 et aucun Docker**.

## 2. Fonctionnalités clés

| Module Desktop | Capacités réelles |
|---|---|
| **Caisse & Dépôt visuel (`F2`)** | Galerie visuelle des vêtements (12 styles PNG haute définition + photos personnalisées), calcul précis `decimal` FCFA, majorations Express/Volumineux, remises promo & acompte |
| **Commandes, QR & PDF (`F3`)** | Codes uniques (`NP-...`, `FAC-...`, `REC-...`), libellé unique, QR code vérifiable (`NYP-DOC|...`), génération PDF réelle QuestPDF (Facture A4, Ticket 80 mm, Étiquettes QR), encaissement & retrait |
| **Clients & B2B (`F4`)** | CRUD Particuliers & Entreprises, préférences WhatsApp / SMS / E-mail, fidélité et historique complet |
| **Catalogue visuel & Tarifs** | Ajout/édition de vêtements avec 12 styles illustrés ou import photo PC (`PNG/JPG/WebP`), génération automatique de la grille tarifaire pour tous les services, codes promo |
| **Atelier & Scan QR (`F6`)** | File de production filtrable par étape, scan QR instantané pour faire avancer automatiquement chaque vêtement |
| **Rangement & Portants (`F5`)** | 4 KPIs en direct, liste des vêtements à ranger avec miniatures, **Ranger auto** (cintre libre + passage au statut Prêt), affectation manuelle en 1 clic, libération de cintre, générateur de portants en masse |
| **Livraisons & Suivi GPS** | Zones & tarifs, affectation livreur, mise à jour GPS + ouverture directe OpenStreetMap, notifications client avec lien GPS temps réel & code OTP ; le lien **expire automatiquement** à la validation OTP ou au retrait |
| **Stocks, Achats & Détachage** | Consommables & mouvements Entrée/Sortie, alertes seuil bas, fournisseurs, bons de commande avec **PDF QR unique** & réception en stock, équipements & maintenance, guide de détachage interactif |
| **Notifications automatiques** | Outbox durable MySQL 8.0 + Hangfire in-process : E-mail SMTP réel (MailKit), WhatsApp Meta Cloud API, SMS Africa's Talking, alertes In-App Windows (System Tray), déclenchement immédiat des rappels |
| **Paramètres & MySQL 8.0** | Changement instantané de thème **Royal Atelier Clair / Sombre** (`Ctrl+D`), test & sauvegarde SQL (`mysqldump`), configuration SMTP/WhatsApp/SMS, comptes personnel PBKDF2-SHA512 et journal d'audit |

## 3. Pile technique (100 % Pur Desktop)

C# 14 · .NET 10 LTS · **WPF XAML Natif (`NyangoPress.Desktop`)** · Generic Host DI · EF Core 10 + **MySQL 8.0 partagée en local (sans Docker)** · Identity PBKDF2-SHA512 · QuestPDF · QRCoder · MailKit · Hangfire In-Process + Outbox MySQL · ClosedXML · FluentValidation · xUnit (211 tests automatisés) · GitHub Actions (`windows-latest`)

## 4. Architecture en couches & Conformité POO C# 14

Architecture strictement en couches (`Domain` → `Application` → `Infrastructure` → `Desktop` / `Setup`) respectant les bonnes pratiques POO et C# 14 : encapsulation avec `field`, héritage & polymorphisme (`BaseEntity.Describe()`), interfaces (`IComparable<StorageLocation>`, `IDisposable`, `IAsyncDisposable`), `decimal` pour toutes les sommes FCFA, `TryParse`, exceptions métier typées (`DomainRuleException`, `StorageLocationOccupiedException`, `TrackingLinkExpiredException`, `InsufficientOrderPaymentException`), zéro bloc `catch` vide, programmation asynchrone non bloquante (`async`/`await`).

```mermaid
flowchart LR
  subgraph LAN["Réseau local du pressing (100 % Bureau · Sans Docker)"]
    DB[("Base MySQL 8.0 Partagée<br/>0.0.0.0:3306")]
    P1["Poste Principal<br/>NyangoPress.Desktop.exe"] --- DB
    P2["Poste Caisse<br/>NyangoPress.Desktop.exe"] --> DB
    P3["Poste Atelier & Rangement<br/>NyangoPress.Desktop.exe"] --> DB
    P4["Poste Manager<br/>NyangoPress.Desktop.exe"] --> DB
  end
  P1 -->|E-mail SMTP · WhatsApp · SMS + lien GPS expirant| CL["Clients"]
```

## 5. Démarrage rapide (sans Docker, sans serveur Web)

**Prérequis :** Windows 10/11, .NET 10 SDK (pour compilation) ou simplement `dist\NyangoPress-Setup-win-x64.exe` (autonome) et MySQL Server 8.0 installé sur le poste principal.

```powershell
git clone https://github.com/DeboraQueen237/NyangoPress.git
cd NyangoPress

# Lancer directement l'application 100 % Desktop (démarre/migre automatiquement MySQL 8.0 local)
dotnet run --project src/NyangoPress.Desktop
```

Pour générer l'installateur graphique Windows autonome (`dist\NyangoPress-Setup-win-x64.exe`) :
```powershell
powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
```

Pour exécuter le contrôle de format, la compilation Release et les **211 tests automatisés** :
```powershell
dotnet format NyangoPress.slnx --verify-no-changes
dotnet build NyangoPress.slnx --configuration Release
dotnet test NyangoPress.slnx --no-build --configuration Release
```

## 6. Structure du dépôt

```
NyangoPress/
├─ src/
│  ├─ NyangoPress.Domain          Entités POO, règles métier, exceptions domaine, codes/QR uniques
│  ├─ NyangoPress.Application     Cas d'usage, interfaces, validateurs FluentValidation
│  ├─ NyangoPress.Infrastructure  EF Core 10 MySQL 8.0, Identity, QuestPDF, QRCoder, MailKit, Hangfire Outbox
│  ├─ NyangoPress.Shared          DTO et énumérations partagés
│  ├─ NyangoPress.Desktop         Application 100 % Bureau WPF (Thème Royal Atelier, 12 écrans, Tray, superviseur MySQL)
│  └─ NyangoPress.Setup           Installateur & désinstallateur Windows GUI (Test MySQL 8.0 + config poste)
├─ installer/                     Scripts d'empaquetage (build-setup.ps1, NyangoPress.iss)
├─ tests/                         211 tests automatisés (205 unitaires + 6 intégration Desktop directe)
└─ docs/                          Guides d'utilisation, déploiement LAN MySQL 8.0 et architecture
```

## 7. Rôles du personnel

| Rôle | Accès rapide (écran connexion) | Compte par défaut | Périmètre |
|---|---|---|---|
| **Administrateur** | `👑 Admin (Direction)` | `admin@nyangopress.cm` / `RoyalAtelier#2026` | Tous modules, paramètres MySQL, messagerie, personnel & audit |
| **Manager** | `📊 Manager Atelier` | `claire.manager@nyangopress.cm` | Catalogue, tarifs, stocks, fournisseurs, notifications & pilotage |
| **Caissier** | `🧾 Caisse / Comptoir` | `debora.caisse@nyangopress.cm` | Caisse visuelle, dépôts, factures/tickets PDF, retraits & clients |
| **Opérateur** | `⚙️ Opérateur Atelier` | `atelier@nyangopress.cm` | File de production, scan QR, rangement sur portants & détachage |
| **Livreur** | `🚚 Livreur / Tournée GPS` | `moussa.livreur@nyangopress.cm` | Tournées de livraison, GPS temps réel & validation OTP client |

## 8. Documentation

- [Guide complet d'utilisation et de tests](docs/GUIDE_UTILISATION_ET_TESTS.md)
- [Déploiement multi-postes sur réseau local (MySQL 8.0 partagé)](docs/DEPLOIEMENT_LAN.md)
- [Guide de démarrage développeur](docs/GUIDE_DEMARRAGE.md)
- [Architecture technique](docs/ARCHITECTURE.md)
