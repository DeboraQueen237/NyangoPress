using Microsoft.EntityFrameworkCore;
using NyangoPress.Api.Hubs;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Api.Endpoints.Notifications;

/// <summary>
/// Centre de notifications (la cloche) de l'employé connecté : /api/me/notifications.
/// Chacun ne voit que ses propres notifications.
/// </summary>
public static class NotificationCenterEndpoints
{
    public static WebApplication MapNotificationCenter(this WebApplication app)
    {
        var group = app.MapGroup("/api/me/notifications")
            .WithTags("Centre de notifications")
            // Tout utilisateur connecté, SAUF s'il doit encore changer son mot de passe temporaire :
            // le refus passe par le middleware d'autorisation (403), exactement comme les autres endpoints.
            .RequireAuthorization(policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(ctx => !ctx.User.HasClaim(c =>
                    c.Type == "must_change_pwd" && string.Equals(c.Value, "true", StringComparison.OrdinalIgnoreCase))));

        group.MapGet("/", GetAsync).WithSummary("Mes notifications (les plus récentes d'abord).");
        group.MapGet("/unread-count", UnreadCountAsync).WithSummary("Nombre de notifications non lues (badge de la cloche).");
        group.MapPost("/{id:guid}/read", MarkReadAsync).WithSummary("Marque une notification comme lue.");
        group.MapPost("/read-all", MarkAllReadAsync).WithSummary("Marque toutes mes notifications comme lues.");
        return app;
    }

    private static IQueryable<InAppNotification> Mine(AppDbContext db, Guid userId)
        => db.Set<InAppNotification>().Where(n => n.UserId == userId);

    private static async Task<IResult> GetAsync(HttpContext http, AppDbContext db, bool? unreadOnly, int? take, CancellationToken ct)
    {
        if (NotificationsHub.UserId(http.User) is not { } userId) return Results.Unauthorized();

        var query = Mine(db, userId).AsNoTracking();
        if (unreadOnly == true) query = query.Where(n => !n.IsRead);

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(Math.Clamp(take ?? 30, 1, 100))
            .Select(n => new InAppNotificationDto(n.Id, n.Title, n.Body, n.Link, n.IsRead, n.CreatedAt))
            .ToListAsync(ct);
        return Results.Ok(items);
    }

    private static async Task<IResult> UnreadCountAsync(HttpContext http, AppDbContext db, CancellationToken ct)
    {
        if (NotificationsHub.UserId(http.User) is not { } userId) return Results.Unauthorized();
        return Results.Ok(new { count = await Mine(db, userId).CountAsync(n => !n.IsRead, ct) });
    }

    private static async Task<IResult> MarkReadAsync(Guid id, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        if (NotificationsHub.UserId(http.User) is not { } userId) return Results.Unauthorized();

        var notification = await Mine(db, userId).FirstOrDefaultAsync(n => n.Id == id, ct);
        if (notification is null) return Results.NotFound();
        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return Results.NoContent();
    }

    private static async Task<IResult> MarkAllReadAsync(HttpContext http, AppDbContext db, CancellationToken ct)
    {
        if (NotificationsHub.UserId(http.User) is not { } userId) return Results.Unauthorized();

        var now = DateTimeOffset.UtcNow;
        var count = await Mine(db, userId).Where(n => !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, now), ct);
        return Results.Ok(new { marked = count });
    }
}
