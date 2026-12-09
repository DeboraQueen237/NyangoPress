using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Application.Employees;
using NyangoPress.Desktop.Services;

namespace NyangoPress.Desktop.Views;

public partial class ProfileView : System.Windows.Controls.UserControl, IRefreshableView
{
    public ProfileView()
    {
        InitializeComponent();
    }

    public async Task RefreshAsync()
    {
        var data = await DesktopUi.Host.RunInScopeAsync(async sp =>
        {
            var svc = sp.GetRequiredService<DesktopAccountService>();
            var profileRes = await svc.GetMyProfileAsync();
            var photoBytes = profileRes.IsSuccess && profileRes.Value?.HasPhoto == true
                ? await svc.LoadMyPhotoBytesAsync()
                : null;
            return (profileRes, photoBytes);
        });

        if (!data.profileRes.IsSuccess || data.profileRes.Value is null)
        {
            var s = DesktopUi.Host.Session;
            ProfileHeaderName.Text = s.FullName;
            ProfileHeaderMeta.Text = $"{s.UserName} · {s.Role}";
            ProfileHeaderEmail.Text = s.Email ?? string.Empty;
            FullNameBox.Text = s.FullName;
            AccountLoginSummary.Text = $"Login : {s.UserName}\nE-mail : {s.Email}\nRôle : {s.Role}";
            return;
        }

        var p = data.profileRes.Value;
        ProfileHeaderName.Text = p.FullName;
        ProfileHeaderMeta.Text = $"Identifiant : {p.UserName}  ·  Rôle : {p.Role}";
        ProfileHeaderEmail.Text = p.Email;
        AvatarInitialsText.Text = ExtractInitials(p.FullName);
        AvatarImage.Source = data.photoBytes is not null ? GarmentImageResolver.FromPngBytes(data.photoBytes) : null;

        FullNameBox.Text = p.FullName;
        PhoneBox.Text = p.PhoneNumber ?? string.Empty;
        WhatsAppBox.Text = p.WhatsAppNumber ?? string.Empty;
        AddressBox.Text = p.Address ?? string.Empty;
        LangCombo.SelectedIndex = string.Equals(p.Language, "en", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        ThemeCombo.SelectedIndex = ThemeManager.IsDark || string.Equals(p.Theme, "dark", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        AccountLoginSummary.Text = $"Login : {p.UserName}\nE-mail : {p.Email}\nRôle : {p.Role}";
    }

    private async void OnSaveProfileClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FullNameBox.Text))
        {
            DesktopUi.ShowToast("Nom requis", "Veuillez renseigner votre nom complet.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var lang = LangCombo.SelectedIndex == 1 ? "en" : "fr";
            var dark = ThemeCombo.SelectedIndex == 1;

            var req = new UpdateProfileRequest(
                FullNameBox.Text.Trim(),
                PhoneBox.Text.Trim(),
                WhatsAppBox.Text.Trim(),
                AddressBox.Text.Trim(),
                lang,
                dark ? "dark" : "light");

            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DesktopAccountService>().UpdateMyProfileAsync(req));

            if (!res.IsSuccess || res.Value is null)
            {
                DesktopUi.ShowToast("Enregistrement refusé", res.Error.Message, "error");
                return;
            }

            DesktopUi.Host.Session.UpdateDisplayProfile(res.Value.FullName, res.Value.Email);
            ThemeManager.ApplyTheme(dark);
            DesktopSettingsStore.Save(DesktopSettingsStore.Load() with { DarkTheme = dark, Language = lang });

            DesktopUi.ShowToast("Profil mis à jour", "Vos informations personnelles ont été enregistrées dans MySQL 8.0.", "success");
            await RefreshAsync();
        }, "UpdateMyProfile", SaveProfileBtn);
    }

    private async void OnUploadPhotoClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisir une photo de profil",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
        };
        if (dlg.ShowDialog() != true) return;

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DesktopAccountService>().SetMyPhotoAsync(dlg.FileName));
            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Photo refusée", res.Error.Message, "error");
                return;
            }

            DesktopUi.ShowToast("Photo mise à jour", "Votre photo de profil a été enregistrée.", "success");
            await RefreshAsync();
        }, "UploadProfilePhoto", UploadPhotoBtn);
    }

    private async void OnChangePasswordClick(object sender, RoutedEventArgs e)
    {
        var cur = CurrentPasswordBox.Password;
        var next = NewPasswordBox.Password;
        var confirm = ConfirmPasswordBox.Password;

        if (string.IsNullOrWhiteSpace(cur) || string.IsNullOrWhiteSpace(next))
        {
            DesktopUi.ShowToast("Mot de passe", "Remplissez tous les champs de mot de passe.", "warning");
            return;
        }
        if (next != confirm)
        {
            DesktopUi.ShowToast("Confirmation", "Les deux nouveaux mots de passe ne correspondent pas.", "warning");
            return;
        }

        await DesktopUi.RunSafeAsync(async () =>
        {
            var res = await DesktopUi.Host.RunInScopeAsync(sp =>
                sp.GetRequiredService<DesktopAccountService>().ChangeMyPasswordAsync(cur, next));

            if (!res.IsSuccess)
            {
                DesktopUi.ShowToast("Modification refusée", res.Error.Message, "error");
                return;
            }

            CurrentPasswordBox.Clear();
            NewPasswordBox.Clear();
            ConfirmPasswordBox.Clear();
            DesktopUi.ShowToast("Mot de passe modifié", "Votre mot de passe a été mis à jour avec succès (PBKDF2-SHA512).", "success");
        }, "ChangeMyPassword", ChangePasswordBtn);
    }

    private static string ExtractInitials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "NP";
        if (parts.Length == 1) return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
        return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
    }
}
