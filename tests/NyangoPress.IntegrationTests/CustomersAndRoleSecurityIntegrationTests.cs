using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Customers;
using NyangoPress.Domain.Identity;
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
}
