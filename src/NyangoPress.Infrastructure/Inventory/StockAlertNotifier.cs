using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Common;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Persistence;

namespace NyangoPress.Infrastructure.Inventory;

/// <summary>
/// Alerte « stock bas » ou « rupture » envoyée aux managers (rôles de la politique ManageStock) :
/// notification dans l'application + e-mail (canaux par défaut d'un employé).
/// </summary>
public interface IStockAlertNotifier
{
    /// <param name="occasion">Rend l'alerte unique : identifiant du mouvement (alerte immédiate) ou date (rappel quotidien).</param>
    Task<int> NotifyAsync(Product product, string occasion, CancellationToken ct);
}

public sealed class StockAlertNotifier(AppDbContext db, INotificationService notifications, ILogger<StockAlertNotifier> logger)
    : IStockAlertNotifier
{
    public async Task<int> NotifyAsync(Product product, string occasion, CancellationToken ct)
    {
        var isOut = product.QuantityOnHand <= 0;
        var managers = await ManagersAsync(ct);
        if (managers.Count == 0)
        {
            logger.LogWarning("Alerte stock pour {Product} : aucun manager actif à prévenir.", product.Name);
            return 0;
        }

        var quantity = product.QuantityOnHand.ToString("0.###", CultureInfo.InvariantCulture);
        var threshold = product.MinThreshold.ToString("0.###", CultureInfo.InvariantCulture);
        var sent = 0;

        foreach (var m in managers)
        {
            var receipt = await notifications.SendAsync(new NotificationRequest
            {
                TemplateKey = isOut ? NotificationTemplateKeys.StockOut : NotificationTemplateKeys.StockLow,
                Recipient = NotificationRecipient.ForUser(m.Id, m.Name, m.Email, null),
                Variables = new Dictionary<string, string>
                {
                    ["ProductName"] = product.Name,
                    ["Quantity"] = quantity,
                    ["Unit"] = product.Unit,
                    ["Threshold"] = threshold
                },
                Priority = isOut ? NotificationPriority.High : NotificationPriority.Normal,
                CorrelationId = $"stock:{product.Id}:{(isOut ? "out" : "low")}:{occasion}:{m.Id}"
            }, ct);
            if (receipt.Queued) sent++;
        }
        return sent;
    }

    private sealed record Manager(Guid Id, string Name, string? Email);

    private async Task<List<Manager>> ManagersAsync(CancellationToken ct)
    {
        var roles = Policies.RolesByPolicy[Policies.ManageStock].ToList();
        return await (
                from u in db.Users
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where u.IsActive && r.Name != null && roles.Contains(r.Name)
                select new Manager(u.Id, u.FullName, u.Email))
            .Distinct()
            .ToListAsync(ct);
    }
}
