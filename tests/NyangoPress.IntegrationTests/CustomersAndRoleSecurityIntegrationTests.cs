using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Application.Employees;
using NyangoPress.Application.Identity;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Common;
using NyangoPress.Domain.Identity;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Shared.Customers;

namespace NyangoPress.IntegrationTests;

public sealed class CustomersAndRoleSecurityIntegrationTests : IClassFixture<DesktopHostTestFixture>
{
    private readonly DesktopHostTestFixture _fx;

    public CustomersAndRoleSecurityIntegrationTests(DesktopHostTestFixture fx) => _fx = fx;

    [Fact]
    public async Task SeededAdminAccount_AuthenticatesWithPbkdf2Password_AndHasAdminRole()
    {
        var (ok, roles) = await _fx.ExecuteAsync(async sp =>
        {
            var um = sp.GetRequiredService<UserManager<AppUser>>();
            var admin = await um.FindByEmailAsync("admin@nyangopress.cm");
            admin.Should().NotBeNull();
            var pwdValid = await um.CheckPasswordAsync(admin!, "RoyalAtelier#2026");
            var userRoles = await um.GetRolesAsync(admin!);
            return (pwdValid, userRoles);
        });

        ok.Should().BeTrue();
        roles.Should().Contain(Roles.Admin);
    }

    [Fact]
    public async Task CustomerCrud_AndPreferencesUpdate_PersistCorrectly()
    {
        var created = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<ICustomerService>().CreateAsync(new CreateCustomerRequest(
                CustomerType.Corporate,
                "Hôtel Sawa Douala",
                $"+23765{Random.Shared.Next(1000000, 9999999)}",
                null,
                "pressing@hotelsawa.cm",
                "Bonanjo, Douala",
                "Contrat blanchisserie hebdomadaire",
                PreferredLanguage.Fr,
                true, true, true, true, true)));

        created.IsSuccess.Should().BeTrue();
        created.Value!.CustomerType.Should().Be(CustomerType.Corporate);

        var updatedPrefs = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<ICustomerService>().UpdatePreferencesAsync(
                created.Value.Id,
                new UpdateContactPreferenceRequest(true, false, true, true, false, PreferredLanguage.En, ContactChannel.Email)));

        updatedPrefs.IsSuccess.Should().BeTrue();
        updatedPrefs.Value!.ContactPreference.PrimaryChannel.Should().Be(ContactChannel.Email);
        updatedPrefs.Value.ContactPreference.PreferredLanguage.Should().Be(PreferredLanguage.En);
    }

    [Fact]
    public async Task StaffAccountCreation_SendsCredentialsNotification_AndUserCanUpdateOwnProfileAndPassword()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var login = $"marie.{suffix}";
        var email = $"marie.{suffix}@nyangopress.cm";
        var phone = $"+23769{Random.Shared.Next(1000000, 9999999)}";
        var tempPassword = PasswordGenerator.Generate();

        var userId = await _fx.ExecuteAsync(async sp =>
        {
            var um = sp.GetRequiredService<UserManager<AppUser>>();
            var db = sp.GetRequiredService<AppDbContext>();
            var notif = sp.GetRequiredService<INotificationService>();

            var u = new AppUser
            {
                Id = Guid.CreateVersion7(),
                UserName = login,
                Email = email,
                EmailConfirmed = true,
                FullName = "Marie Comptoir",
                PhoneNumber = phone,
                IsActive = true,
                BranchId = DefaultBranch.Id
            };
            (await um.CreateAsync(u, tempPassword)).Succeeded.Should().BeTrue();
            (await um.AddToRoleAsync(u, Roles.Cashier)).Succeeded.Should().BeTrue();
            db.Set<EmployeeProfile>().Add(new EmployeeProfile { UserId = u.Id, BranchId = DefaultBranch.Id, WhatsAppNumber = phone });
            await db.SaveChangesAsync();

            var receipt = await notif.SendAsync(new NotificationRequest
            {
                TemplateKey = NotificationTemplateKeys.AccountCreated,
                Recipient = NotificationRecipient.ForUser(u.Id, u.FullName, u.Email, phone, "fr"),
                Variables = new Dictionary<string, string>
                {
                    ["UserName"] = login,
                    ["TemporaryPassword"] = tempPassword,
                    ["LoginUrl"] = "NyangoPress Desktop"
                },
                Channels = [NotificationChannel.Email, NotificationChannel.WhatsApp, NotificationChannel.Sms],
                Priority = NotificationPriority.High
            });

            receipt.Queued.Should().BeTrue();
            receipt.Channels.Should().Contain(NotificationChannel.Email);
            receipt.Channels.Should().Contain(NotificationChannel.Sms);
            return u.Id;
        });

        // Vérifier que les messages Outbox contiennent le login et le mot de passe temporaire
        var outbox = await _fx.ExecuteAsync(sp =>
            sp.GetRequiredService<AppDbContext>().Set<NotificationMessage>().AsNoTracking()
                .Where(m => m.UserId == userId)
                .ToListAsync());
        outbox.Should().NotBeEmpty();
        outbox.All(m => m.Body.Contains(login) && m.Body.Contains(tempPassword)).Should().BeTrue();

        // L'employé modifie son propre profil et son mot de passe
        var newPassword = "NouveauPass#2026!";
        await _fx.ExecuteAsync(async sp =>
        {
            var profileSvc = sp.GetRequiredService<ProfileService>();
            var um = sp.GetRequiredService<UserManager<AppUser>>();

            var upd = await profileSvc.UpdateAsync(userId, new UpdateProfileRequest(
                "Marie Comptoir Royal", phone, phone, "Bonapriso, Douala", "fr", "dark"), CancellationToken.None);
            upd.IsSuccess.Should().BeTrue();
            upd.Value!.FullName.Should().Be("Marie Comptoir Royal");

            var user = await um.FindByIdAsync(userId.ToString());
            (await um.ChangePasswordAsync(user!, tempPassword, newPassword)).Succeeded.Should().BeTrue();
            (await um.CheckPasswordAsync(user!, newPassword)).Should().BeTrue();
        });
    }
}
