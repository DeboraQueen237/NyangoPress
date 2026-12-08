# Guide de démarrage développeur — NyangoPress Desktop (MySQL 8.0, sans Docker)

## 1. Prérequis
| Outil | Rôle | Vérification |
|---|---|---|
| **.NET 10 SDK** (Windows x64) | Compiler API, UI, WPF Desktop & Setup | `dotnet --version` |
| **MySQL Server 8.0** (natif Windows) | Base de données locale partagée (sans Docker) | `mysql --version` |
| **Git** | Gestion de versions | `git --version` |
| **dotnet-ef** | Migrations EF Core | `dotnet tool install --global dotnet-ef` |

## 2. Cloner et configurer la base MySQL 8.0 locale partagée
```powershell
git clone https://github.com/DeboraQueen237/NyangoPress.git
cd NyangoPress
git switch develop

# Configurer les secrets locaux de l'API (jamais versionnés)
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;" --project src/NyangoPress.Api
dotnet user-secrets set "Jwt:Key" "VOTRE_CLE_SECRETE_ALEATOIRE_64_CARACTERES_MINIMUM_NYANGOPRESS_2026" --project src/NyangoPress.Api
```

## 3. Appliquer la migration initiale MySQL et lancer NyangoPress Desktop
> **Astuce :** si MySQL 8.0 ne tourne pas encore en service Windows, le lancement de `NyangoPress.Desktop` démarre automatiquement une instance locale partagée `mysqld.exe` sur `0.0.0.0:3306` avec la base `nyangopress` et l'utilisateur `'nyango'@'%'`.

```powershell
# Appliquer les migrations EF Core sur MySQL 8.0
dotnet ef database update --project src/NyangoPress.Infrastructure --startup-project src/NyangoPress.Api

# Lancer l'application de bureau native (démarre automatiquement MySQL + API)
dotnet run --project src/NyangoPress.Desktop
```

## 4. Vérifier la qualité et exécuter les tests
```powershell
dotnet format NyangoPress.slnx --verify-no-changes
dotnet build NyangoPress.slnx --configuration Release
dotnet test NyangoPress.slnx --no-build --configuration Release
```

## 5. Empaqueter l'installateur Windows Desktop
```powershell
powershell -ExecutionPolicy Bypass -File installer\build-setup.ps1
```
L'installateur autonome est généré dans `dist\NyangoPress-Setup-win-x64.exe` (et l'archive portable dans `dist\NyangoPress-Desktop-win-x64.zip`).

Pour le guide détaillé des tests manuels, scénarios métier, impression PDF/QR et notifications, consultez [docs/GUIDE_UTILISATION_ET_TESTS.md](GUIDE_UTILISATION_ET_TESTS.md).
