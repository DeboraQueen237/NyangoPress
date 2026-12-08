using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Desktop.Services;
using NyangoPress.Domain.Identity;

namespace NyangoPress.Desktop.Views;

public partial class LoginView : System.Windows.Controls.UserControl
{
    public LoginView()
    {
        InitializeComponent();
        LoginPasswordBox.Password = "RoyalAtelier#2026";
        Loaded += OnLoginLoaded;
    }

    private async void OnLoginLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var (email, defaultPwd) = await DesktopUi.Host.RunInScopeAsync(async sp =>
            {
                var um = sp.GetRequiredService<UserManager<AppUser>>();
                if (await um.FindByEmailAsync("admin@nyangopress.cm") is not null)
                    return ("admin@nyangopress.cm", "RoyalAtelier#2026");

                var admins = await um.GetUsersInRoleAsync(Roles.Admin);
                var firstAdmin = admins.FirstOrDefault(u => u.IsActive);
                if (firstAdmin?.Email is not null)
                    return (firstAdmin.Email, firstAdmin.Email.Contains("admin.pressing", StringComparison.OrdinalIgnoreCase) ? "NyangoPress@2026" : "RoyalAtelier#2026");

                return ("admin@nyangopress.cm", "RoyalAtelier#2026");
            });

            LoginEmailBox.Text = email;
            LoginPasswordBox.Password = defaultPwd;
        }
        catch (Exception ex)
        {
            DesktopDiagnostics.LogError("LoginViewPrefill", ex);
        }
    }

    private async void OnSignInClick(object sender, RoutedEventArgs e)
    {
        await PerformLoginAsync();
    }

    private async void OnPasswordKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            await PerformLoginAsync();
    }

    private async Task PerformLoginAsync()
    {
        LoginErrorText.Visibility = Visibility.Collapsed;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var auth = DesktopUi.Host.Services.GetRequiredService<DesktopAuthService>();
            var (ok, message) = await auth.LoginWithPasswordAsync(LoginEmailBox.Text, LoginPasswordBox.Password);
            if (!ok)
            {
                LoginErrorText.Text = message;
                LoginErrorText.Visibility = Visibility.Visible;
                return;
            }

            DesktopUi.LoginSucceeded?.Invoke();
        }, "LoginWithPassword", SignInButton);
    }

    private async void OnQuickRoleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string role } btn) return;

        LoginErrorText.Visibility = Visibility.Collapsed;
        await DesktopUi.RunSafeAsync(async () =>
        {
            var auth = DesktopUi.Host.Services.GetRequiredService<DesktopAuthService>();
            var (ok, message) = await auth.QuickLoginByRoleAsync(role);
            if (!ok)
            {
                LoginErrorText.Text = message;
                LoginErrorText.Visibility = Visibility.Visible;
                return;
            }

            DesktopUi.LoginSucceeded?.Invoke();
        }, $"QuickLogin:{role}", btn);
    }
}
