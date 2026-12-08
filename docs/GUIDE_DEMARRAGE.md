# Guide de démarrage développeur — NyangoPress Desktop (100 % Natif Windows + MySQL 8.0)

## 1. Prérequis
| Outil | Rôle | Vérification |
|---|---|---|
| **.NET 10 SDK** (Windows x64) | Compiler Domain, Application, Infrastructure, WPF Desktop & Setup | `dotnet --version` |
| **MySQL Server 8.0** (natif Windows) | Base de données locale partagée (sans Docker, sans API Web) | `mysql --version` |
| **Git** | Gestion de versions | `git --version` |
| **dotnet-ef** | Migrations EF Core | `dotnet tool install --global dotnet-ef` |

## 2. Cloner et lancer l'application Desktop (zéro serveur Web, zéro Docker)
> **Astuce :** si MySQL 8.0 ne tourne pas encore en service Windows, le lancement de `NyangoPress.Desktop` démarre automatiquement une instance locale partagée `mysqld.exe` sur `0.0.0.0:3306` avec la base `nyangopress` et l'utilisateur `'nyango'@'%'`, applique les migrations EF Core 10 et charge les données de démarrage.

```powershell
git clone https://github.com/DeboraQueen237/NyangoPress.git
cd NyangoPress
git switch develop

# Lancer l'application 100 % bureau Windows (connexion directe MySQL 8.0)
dotnet run --project src/NyangoPress.Desktop
```

Pour appliquer manuellement les migrations EF Core (si souhaité) :
```powershell
dotnet ef database update --project src/NyangoPress.Infrastructure --startup-project src/NyangoPress.Infrastructure
```

## 3. Vérifier la qualité, le formatage et exécuter tous les tests
```powershell
dotnet format NyangoPress.slnx --verify-no-changes
dotnet build NyangoPress.slnx --configuration Release
dotnet test NyangoPress.slnx --no-build --configuration Release
```

## 4. Empaqueter l'installateur Windows Desktop autonome
```powershell
powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
```
L'installateur autonome est généré dans `dist\NyangoPress-Setup-win-x64.exe` (et l'archive portable dans `dist\NyangoPress-Desktop-win-x64.zip`).

Pour le guide détaillé des tests manuels, scénarios métier, impression PDF/QR, rangement et notifications, consultez [docs/GUIDE_UTILISATION_ET_TESTS.md](GUIDE_UTILISATION_ET_TESTS.md).
