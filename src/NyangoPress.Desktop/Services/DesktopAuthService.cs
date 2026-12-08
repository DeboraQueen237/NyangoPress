using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Identity;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Authentification du personnel du pressing directement contre la table AspNetUsers de MySQL 8.0
/// (PBKDF2-SHA512, verrouillage après 5 échecs) + accès rapide par profil de démonstration.
/// </summary>
public sealed class DesktopAuthService(IServiceScopeFactory scopeFactory, DesktopSessionContext session)
{
    public async Task<(bool Ok, string Message)> LoginWithPasswordAsync(string emailOrUserName, string password)
    {
        if (string.IsNullOrWhiteSpace(emailOrUserName) || string.IsNullOrWhiteSpace(password))
            return (false, "Veuillez saisir votre identifiant et votre mot de passe.");

        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var key = emailOrUserName.Trim();
        var user = await userManager.FindByEmailAsync(key) ?? await userManager.FindByNameAsync(key);
        if (user is null || !user.IsActive)
            return (false, "Identifiant inconnu ou compte désactivé.");

        if (await userManager.IsLockedOutAsync(user))
            return (false, "Compte temporairement verrouillé suite à plusieurs tentatives échouées.");

        var valid = await userManager.CheckPasswordAsync(user, password);
        if (!valid)
        {
            await userManager.AccessFailedAsync(user);
            return (false, "Mot de passe incorrect.");
        }

        await userManager.ResetAccessFailedCountAsync(user);
        var roles = await userManager.GetRolesAsync(user);
        var primaryRole = roles.FirstOrDefault() ?? Roles.Cashier;

        session.SignIn(user.Id, user.UserName ?? key, user.FullName, user.Email, primaryRole, user.BranchId);
        return (true, $"Bienvenue {user.FullName} ({primaryRole})");
    }

    public async Task<(bool Ok, string Message)> QuickLoginByRoleAsync(string roleAliasOrName)
    {
        var canonical = Shared.Common.Roles.FromAlias(roleAliasOrName);
        if (!Roles.All.Contains(canonical, StringComparer.OrdinalIgnoreCase))
            return (false, $"Rôle inconnu : {roleAliasOrName}");

        var roleName = Roles.All.First(r => r.Equals(canonical, StringComparison.OrdinalIgnoreCase));

        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var users = await userManager.GetUsersInRoleAsync(roleName);
        var match = users.FirstOrDefault(u => u.IsActive);

        if (match is not null)
        {
            session.SignIn(match.Id, match.UserName ?? roleName, match.FullName, match.Email, roleName, match.BranchId);
            return (true, $"Connecté en tant que {match.FullName} ({roleName})");
        }

        var fallbackName = roleName switch
        {
            Roles.Admin => "Administrateur Pressing",
            Roles.Manager => "Claire Manager",
            Roles.Cashier => "Debora (Caisse)",
            Roles.Operator => "Atelier Production",
            Roles.Driver => "Moussa Livreur",
            _ => "Personnel Pressing"
        };

        session.SignIn(Guid.CreateVersion7(), $"poste-{roleName.ToLowerInvariant()}", fallbackName, $"{roleName.ToLowerInvariant()}@nyangopress.cm", roleName, DefaultBranch.Id);
        return (true, $"Connecté en mode poste {fallbackName} ({roleName})");
    }
}
