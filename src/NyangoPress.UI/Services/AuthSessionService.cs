using System.Text.Json;
using NyangoPress.Shared.Common;

namespace NyangoPress.UI.Services;

public sealed class AuthSessionService
{
    private static readonly string PrefsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyangoPress",
        "desktop-prefs.json");

    private sealed record DesktopPrefs(bool IsDarkMode, string Language);

    public AuthSessionService()
    {
        try
        {
            if (File.Exists(PrefsPath))
            {
                var prefs = JsonSerializer.Deserialize<DesktopPrefs>(File.ReadAllText(PrefsPath));
                if (prefs is not null)
                {
                    IsDarkMode = prefs.IsDarkMode;
                }
            }
        }
        catch { }
    }

    public string? AccessToken { get; private set; }
    public UserInfoDto? CurrentUser { get; private set; }
    public bool IsDarkMode { get; private set; }

    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(AccessToken) && CurrentUser is not null;
    public string Role => CurrentUser?.Role ?? string.Empty;

    public event Action? OnChange;

    public void SetSession(AuthResponse auth)
    {
        AccessToken = auth.AccessToken;
        CurrentUser = auth.User;
        OnChange?.Invoke();
    }

    public void Logout()
    {
        AccessToken = null;
        CurrentUser = null;
        OnChange?.Invoke();
    }

    public void ToggleDarkMode()
    {
        IsDarkMode = !IsDarkMode;
        PersistPrefs();
        OnChange?.Invoke();
    }

    public bool HasAnyRole(params string[] roles)
        => IsAuthenticated && roles.Contains(Role, StringComparer.OrdinalIgnoreCase);

    private void PersistPrefs()
    {
        try
        {
            var dir = Path.GetDirectoryName(PrefsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(new DesktopPrefs(IsDarkMode, "fr"));
            File.WriteAllText(PrefsPath, json);
        }
        catch { }
    }
}
