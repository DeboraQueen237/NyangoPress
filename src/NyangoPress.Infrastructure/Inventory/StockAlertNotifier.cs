using System.Globalization;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Common;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Inventory;
using NyangoPress.Domain.Notifications;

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

public sealed class StockAlertNotifier(ManagerDirectory directory, INotificationService notifications, ILogger<StockAlertNotifier> logger)
    : IStockAlertNotifier
{
    public async Task<int> NotifyAsync(Product product, string occasion, CancellationToken ct)
    {
        var isOut = product.QuantityOnHand <= 0;
        var managers = await directory.GetAsync(Policies.ManageStock, ct);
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
}
