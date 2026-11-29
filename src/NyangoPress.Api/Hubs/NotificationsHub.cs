using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace NyangoPress.Api.Hubs;

/// <summary>
/// Hub SignalR des notifications in-app : /hubs/notifications.
/// Côté client (Dev 4) : écouter l'événement "notification" (InAppNotificationDto).
/// Connexion avec le jeton JWT : ?access_token=... (WebSocket) ou en-tête Authorization.
/// </summary>
[Authorize]
public sealed class NotificationsHub : Hub
{
    public const string Path = "/hubs/notifications";
    public const string NotificationEvent = "notification";

    public static string UserGroup(Guid userId) => $"user:{userId}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        // Même règle que les endpoints : mot de passe temporaire à changer d'abord.
        if (user is null || user.HasClaim("must_change_pwd", "true") || UserId(user) is not { } id)
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(id));
        await base.OnConnectedAsync();
    }

    internal static Guid? UserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
