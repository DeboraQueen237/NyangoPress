using System.IO;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Application.Employees;
using NyangoPress.Application.Identity;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Identity;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Desktop.Services;

public sealed record StaffAccountSummary(
    Guid Id,
    string UserName,
    string FullName,
    string Email,
    string? PhoneNumber,
    string? WhatsAppNumber,
    string? Address,
    string Role,
    bool IsActive,
    DateTimeOffset? LastLoginAt);

public sealed record CreateStaffAccountInput(
    string UserName,
    string FullName,
    string Email,
    string? PhoneNumber,
    string? WhatsAppNumber,
    string? Address,
    string Role,
    string? CustomPassword,
    string Language = "fr");

public sealed record CreatedStaffAccountResult(
    StaffAccountSummary Account,
    string TemporaryPassword,
    IReadOnlyList<NotificationChannel> NotifiedChannels);

/// <summary>
/// Service Desktop dédié à la gestion du profil personnel (tout employé)
/// et à l'administration des comptes personnel (Admin / Manager) avec envoi
/// automatique immédiat des identifiants par E-mail, WhatsApp et/ou SMS.
/// </summary>
public sealed class DesktopAccountService(
    UserManager<AppUser> userManager,
    AppDbContext db,
    ProfileService profileService,
    ICurrentUser currentUser,
    IAuditService auditService,
    INotificationService notificationService,
    OutboxProcessor outboxProcessor)
{
    public Task<Result<ProfileDto>> GetMyProfileAsync(CancellationToken ct = default)
    {
        if (currentUser.UserId is not { } uid)
            return Task.FromResult<Result<ProfileDto>>(Error.Forbidden("Profile.Unauthenticated", "Aucun utilisateur connecté."));
        return profileService.GetAsync(uid, ct);
    }

    public async Task<Result<ProfileDto>> UpdateMyProfileAsync(UpdateProfileRequest request, CancellationToken ct = default)
    {
        if (currentUser.UserId is not { } uid)
            return Error.Forbidden("Profile.Unauthenticated", "Aucun utilisateur connecté.");
        if (string.IsNullOrWhiteSpace(request.FullName))
            return Error.Validation("Profile.FullNameRequired", "Le nom complet est obligatoire.");

        var res = await profileService.UpdateAsync(uid, request, ct);
        if (res.IsSuccess)
        {
            await auditService.LogAsync("Profile.Updated", nameof(AppUser), uid.ToString(), newValues: new { request.FullName, request.PhoneNumber, request.Language }, ct: ct);
        }
        return res;
    }

    public async Task<Result> SetMyPhotoAsync(string filePath, CancellationToken ct = default)
    {
        if (currentUser.UserId is not { } uid)
            return Error.Forbidden("Profile.Unauthenticated", "Aucun utilisateur connecté.");
        if (!File.Exists(filePath))
            return Error.Validation("Profile.FileMissing", "Fichier image introuvable.");

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var mime = ext switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        await using var fs = File.OpenRead(filePath);
        return await profileService.SetPhotoAsync(uid, fs, mime, ct);
    }

    public async Task<byte[]?> LoadMyPhotoBytesAsync(CancellationToken ct = default)
    {
        if (currentUser.UserId is not { } uid) return null;
        var res = await profileService.OpenPhotoAsync(uid, ct);
        if (res.IsFailure || res.Value is null) return null;

        await using var stream = res.Value.Content;
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        return ms.ToArray();
    }

    public async Task<Result> ChangeMyPasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        if (currentUser.UserId is not { } uid)
            return Error.Forbidden("Auth.Unauthenticated", "Aucun utilisateur connecté.");
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
            return Error.Validation("Auth.PasswordRequired", "Veuillez saisir votre mot de passe actuel et le nouveau mot de passe.");

        var user = await userManager.FindByIdAsync(uid.ToString());
        if (user is null || !user.IsActive)
            return Error.NotFound("Auth.UserNotFound", "Compte utilisateur introuvable.");

        var changed = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!changed.Succeeded)
            return Error.Validation("Auth.ChangePasswordFailed", string.Join(" ", changed.Errors.Select(e => e.Description)));

        user.MustChangePassword = false;
        await userManager.UpdateAsync(user);
        await auditService.LogAsync("Profile.PasswordChanged", nameof(AppUser), user.Id.ToString(), ct: ct);
        return Result.Success();
    }

    public async Task<IReadOnlyList<StaffAccountSummary>> ListStaffAsync(string? search = null, CancellationToken ct = default)
    {
        var staffRoles = Roles.Staff.ToList();
        var query =
            from u in db.Set<AppUser>().AsNoTracking().Include(x => x.Profile)
            join ur in db.Set<IdentityUserRole<Guid>>() on u.Id equals ur.UserId
            join r in db.Set<AppRole>() on ur.RoleId equals r.Id
            where staffRoles.Contains(r.Name!)
            orderby u.FullName
            select new StaffAccountSummary(
                u.Id,
                u.UserName ?? string.Empty,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                u.Profile != null ? u.Profile.WhatsAppNumber : null,
                u.Profile != null ? u.Profile.Address : null,
                r.Name ?? Roles.Cashier,
                u.IsActive,
                u.LastLoginAt);

        var list = await query.ToListAsync(ct);
        if (string.IsNullOrWhiteSpace(search)) return list;

        var s = search.Trim();
        return list.Where(x =>
            x.FullName.Contains(s, StringComparison.OrdinalIgnoreCase)
            || x.UserName.Contains(s, StringComparison.OrdinalIgnoreCase)
            || x.Email.Contains(s, StringComparison.OrdinalIgnoreCase)
            || (x.PhoneNumber?.Contains(s, StringComparison.OrdinalIgnoreCase) == true)).ToList();
    }

    public async Task<Result<CreatedStaffAccountResult>> CreateStaffAccountAsync(CreateStaffAccountInput input, CancellationToken ct = default)
    {
        if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.Manager))
            return Error.Forbidden("Staff.Forbidden", "Seuls un Administrateur ou un Manager peuvent créer un compte.");

        if (!Roles.Staff.Contains(input.Role))
            return Error.Validation("Staff.InvalidRole", "Rôle employé invalide.");

        if (input.Role == Roles.Admin && !currentUser.IsInRole(Roles.Admin))
            return Error.Forbidden("Staff.AdminOnly", "Seul un Administrateur peut créer un compte Administrateur.");

        var userName = input.UserName.Trim();
        var fullName = input.FullName.Trim();
        var email = input.Email.Trim();

        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email))
            return Error.Validation("Staff.RequiredFields", "Nom complet, identifiant (login) et e-mail sont obligatoires.");

        if (await userManager.FindByNameAsync(userName) is not null)
            return Error.Conflict("Staff.UserNameTaken", $"L'identifiant « {userName} » existe déjà.");

        if (await userManager.FindByEmailAsync(email) is not null)
            return Error.Conflict("Staff.EmailTaken", $"L'adresse e-mail « {email} » est déjà utilisée.");

        var password = string.IsNullOrWhiteSpace(input.CustomPassword)
            ? PasswordGenerator.Generate()
            : input.CustomPassword.Trim();

        var phone = Clean(input.PhoneNumber);
        var whatsapp = Clean(input.WhatsAppNumber) ?? phone;

        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = userName,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            PhoneNumber = phone,
            IsActive = true,
            MustChangePassword = true,
            BranchId = currentUser.BranchId == Guid.Empty ? DefaultBranch.Id : currentUser.BranchId
        };

        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
            return Error.Validation("Staff.CreateFailed", string.Join(" ", created.Errors.Select(e => e.Description)));

        var addedRole = await userManager.AddToRoleAsync(user, input.Role);
        if (!addedRole.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Error.Failure("Staff.RoleFailed", string.Join(" ", addedRole.Errors.Select(e => e.Description)));
        }

        var profile = new EmployeeProfile
        {
            UserId = user.Id,
            BranchId = user.BranchId,
            WhatsAppNumber = whatsapp,
            Address = Clean(input.Address),
            Language = string.IsNullOrWhiteSpace(input.Language) ? "fr" : input.Language
        };
        db.Set<EmployeeProfile>().Add(profile);
        await db.SaveChangesAsync(ct);

        await auditService.LogAsync(
            "Employee.Created",
            nameof(AppUser),
            user.Id.ToString(),
            newValues: new { user.UserName, user.FullName, user.Email, user.PhoneNumber, Role = input.Role },
            ct: ct);

        var notifiedChannels = await SendCredentialsNotificationAsync(user, whatsapp ?? phone, input.Role, password, profile.Language, ct);

        var summary = new StaffAccountSummary(
            user.Id, user.UserName!, user.FullName, user.Email!, user.PhoneNumber,
            profile.WhatsAppNumber, profile.Address, input.Role, user.IsActive, user.LastLoginAt);

        return new CreatedStaffAccountResult(summary, password, notifiedChannels);
    }

    public async Task<Result<StaffAccountSummary>> UpdateStaffAccountAsync(
        Guid userId,
        string fullName,
        string email,
        string? phoneNumber,
        string? whatsAppNumber,
        string? address,
        string newRole,
        CancellationToken ct = default)
    {
        if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.Manager))
            return Error.Forbidden("Staff.Forbidden", "Seuls un Administrateur ou un Manager peuvent modifier un compte.");

        var user = await userManager.Users.Include(u => u.Profile).FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Error.NotFound("Staff.NotFound", "Compte employé introuvable.");

        var currentRoles = await userManager.GetRolesAsync(user);
        var currentRole = currentRoles.FirstOrDefault() ?? Roles.Cashier;

        if ((currentRole == Roles.Admin || newRole == Roles.Admin) && !currentUser.IsInRole(Roles.Admin))
            return Error.Forbidden("Staff.AdminOnly", "Seul un Administrateur peut modifier un compte Administrateur.");

        if (user.Id == currentUser.UserId && !string.Equals(currentRole, newRole, StringComparison.OrdinalIgnoreCase))
            return Error.Forbidden("Staff.OwnRole", "Vous ne pouvez pas modifier votre propre rôle.");

        user.FullName = fullName.Trim();
        user.Email = email.Trim();
        user.NormalizedEmail = userManager.NormalizeEmail(user.Email);
        user.PhoneNumber = Clean(phoneNumber);

        user.Profile ??= new EmployeeProfile { UserId = user.Id, BranchId = user.BranchId };
        if (db.Entry(user.Profile).State == EntityState.Detached)
            db.Set<EmployeeProfile>().Add(user.Profile);
        user.Profile.WhatsAppNumber = Clean(whatsAppNumber) ?? user.PhoneNumber;
        user.Profile.Address = Clean(address);

        var upd = await userManager.UpdateAsync(user);
        if (!upd.Succeeded)
            return Error.Validation("Staff.UpdateFailed", string.Join(" ", upd.Errors.Select(e => e.Description)));

        if (!string.Equals(currentRole, newRole, StringComparison.OrdinalIgnoreCase))
        {
            await userManager.RemoveFromRolesAsync(user, currentRoles);
            await userManager.AddToRoleAsync(user, newRole);
        }

        await auditService.LogAsync("Employee.Updated", nameof(AppUser), user.Id.ToString(), newValues: new { user.FullName, user.Email, Role = newRole }, ct: ct);

        return new StaffAccountSummary(
            user.Id, user.UserName ?? string.Empty, user.FullName, user.Email ?? string.Empty,
            user.PhoneNumber, user.Profile.WhatsAppNumber, user.Profile.Address, newRole, user.IsActive, user.LastLoginAt);
    }

    public async Task<Result> ToggleStaffActiveAsync(Guid userId, CancellationToken ct = default)
    {
        if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.Manager))
            return Error.Forbidden("Staff.Forbidden", "Action réservée aux Administrateurs et Managers.");
        if (currentUser.UserId == userId)
            return Error.Forbidden("Staff.SelfDeactivate", "Vous ne pouvez pas désactiver votre propre compte.");

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return Error.NotFound("Staff.NotFound", "Compte introuvable.");

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Contains(Roles.Admin) && !currentUser.IsInRole(Roles.Admin))
            return Error.Forbidden("Staff.AdminOnly", "Seul un Administrateur peut désactiver un Administrateur.");

        user.IsActive = !user.IsActive;
        await userManager.UpdateAsync(user);
        await auditService.LogAsync(user.IsActive ? "Employee.Reactivated" : "Employee.Deactivated", nameof(AppUser), user.Id.ToString(), ct: ct);
        return Result.Success();
    }

    public async Task<Result<CreatedStaffAccountResult>> ResetStaffPasswordAndNotifyAsync(Guid userId, CancellationToken ct = default)
    {
        if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.Manager))
            return Error.Forbidden("Staff.Forbidden", "Action réservée aux Administrateurs et Managers.");

        var user = await userManager.Users.Include(u => u.Profile).FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Error.NotFound("Staff.NotFound", "Compte employé introuvable.");

        var role = (await userManager.GetRolesAsync(user)).FirstOrDefault() ?? Roles.Cashier;
        if (role == Roles.Admin && !currentUser.IsInRole(Roles.Admin))
            return Error.Forbidden("Staff.AdminOnly", "Seul un Administrateur peut réinitialiser un compte Administrateur.");

        var newPassword = PasswordGenerator.Generate();
        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, newPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.MustChangePassword = true;
        var upd = await userManager.UpdateAsync(user);
        if (!upd.Succeeded)
            return Error.Failure("Staff.ResetFailed", string.Join(" ", upd.Errors.Select(e => e.Description)));

        await auditService.LogAsync("Employee.PasswordReset", nameof(AppUser), user.Id.ToString(), ct: ct);

        var contactPhone = user.Profile?.WhatsAppNumber ?? user.PhoneNumber;
        var channels = await SendCredentialsNotificationAsync(user, contactPhone, role, newPassword, user.Profile?.Language ?? "fr", ct);

        var summary = new StaffAccountSummary(
            user.Id, user.UserName ?? string.Empty, user.FullName, user.Email ?? string.Empty,
            user.PhoneNumber, user.Profile?.WhatsAppNumber, user.Profile?.Address, role, user.IsActive, user.LastLoginAt);

        return new CreatedStaffAccountResult(summary, newPassword, channels);
    }

    private async Task<IReadOnlyList<NotificationChannel>> SendCredentialsNotificationAsync(
        AppUser user,
        string? phone,
        string role,
        string temporaryPassword,
        string language,
        CancellationToken ct)
    {
        var channels = new List<NotificationChannel>();
        if (!string.IsNullOrWhiteSpace(user.Email))
            channels.Add(NotificationChannel.Email);
        if (!string.IsNullOrWhiteSpace(phone))
        {
            channels.Add(NotificationChannel.WhatsApp);
            channels.Add(NotificationChannel.Sms);
        }

        if (channels.Count == 0)
            return [];

        var receipt = await notificationService.SendAsync(new NotificationRequest
        {
            TemplateKey = NotificationTemplateKeys.AccountCreated,
            Recipient = NotificationRecipient.ForUser(user.Id, user.FullName, user.Email, phone, language),
            Variables = new Dictionary<string, string>
            {
                ["UserName"] = $"{user.UserName} (E-mail : {user.Email} · Rôle : {role})",
                ["TemporaryPassword"] = temporaryPassword,
                ["LoginUrl"] = "Application NyangoPress Desktop"
            },
            Channels = channels,
            Priority = NotificationPriority.High,
            CorrelationId = $"staff-credentials:{user.Id}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"
        }, ct);

        try
        {
            await outboxProcessor.ProcessPendingAsync(ct);
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError("StaffCredentialsOutbox", ex);
        }

        return receipt.Channels;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
