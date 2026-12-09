using NyangoPress.Application.Common;
using NyangoPress.Application.Inventory;
using NyangoPress.Domain.Common;

namespace NyangoPress.Desktop.Services;

/// <summary>
/// Contexte de session de l'employé connecté sur le poste Desktop.
/// Implémente ICurrentUser et IOperatorContext directement en mémoire (zéro jeton HTTP).
/// </summary>
public sealed class DesktopSessionContext : ICurrentUser, IOperatorContext
{
    public Guid? UserId { get; private set; }
    public Guid BranchId { get; private set; } = DefaultBranch.Id;
    public string? UserName { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Role { get; private set; }
    public string? IpAddress => "127.0.0.1";
    public bool IsAuthenticated => UserId.HasValue;

    public event Action? SessionChanged;

    public bool IsInRole(string role)
        => !string.IsNullOrWhiteSpace(Role)
           && Role.Equals(role, StringComparison.OrdinalIgnoreCase);

    public bool HasAnyRole(params string[] roles)
        => IsAuthenticated && roles.Any(IsInRole);

    public void SignIn(Guid userId, string userName, string fullName, string? email, string role, Guid? branchId)
    {
        UserId = userId;
        UserName = userName;
        FullName = fullName;
        Email = email;
        Role = role;
        BranchId = branchId ?? DefaultBranch.Id;
        SessionChanged?.Invoke();
    }

    public void SignOut()
    {
        UserId = null;
        UserName = null;
        FullName = string.Empty;
        Email = null;
        Role = null;
        BranchId = DefaultBranch.Id;
        SessionChanged?.Invoke();
    }

    public void UpdateDisplayProfile(string fullName, string? email)
    {
        FullName = fullName;
        if (!string.IsNullOrWhiteSpace(email))
            Email = email;
        SessionChanged?.Invoke();
    }
}
