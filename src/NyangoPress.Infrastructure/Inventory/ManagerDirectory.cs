using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Inventory;

public sealed record StaffContact(Guid Id, string Name, string? Email);

/// <summary>Employés actifs ayant les rôles d'une politique (ex. ManageStock → Admin, Manager), pour les alertes.</summary>
public sealed class ManagerDirectory(AppDbContext db)
{
    public async Task<IReadOnlyList<StaffContact>> GetAsync(string policy, CancellationToken ct)
    {
        var roles = Policies.RolesByPolicy[policy].ToList();
        return await (
                from u in db.Users
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where u.IsActive && r.Name != null && roles.Contains(r.Name)
                select new StaffContact(u.Id, u.FullName, u.Email))
            .Distinct()
            .ToListAsync(ct);
    }
}
