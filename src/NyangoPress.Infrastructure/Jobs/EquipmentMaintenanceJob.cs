using System.Globalization;
using Hangfire;
using Microsoft.Extensions.Logging;
using NyangoPress.Application.Common;
using NyangoPress.Application.Equipment;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;
using NyangoPress.Infrastructure.Inventory;

namespace NyangoPress.Infrastructure.Jobs;

/// <summary>
/// Chaque matin : prévient les managers des maintenances dues dans les 3 jours (ou en retard).
/// Un seul message par équipement et par échéance (l'échéance fait partie de l'identifiant anti-doublon).
/// </summary>
public sealed class EquipmentMaintenanceJob(
    IEquipmentService equipment,
    ManagerDirectory directory,
    INotificationService notifications,
    ILogger<EquipmentMaintenanceJob> logger)
{
    public const int WarningDays = 3;
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    [AutomaticRetry(Attempts = 1)]
    public async Task RunAsync(CancellationToken ct)
    {
        var due = await equipment.GetMaintenanceDueAsync(WarningDays, ct);
        if (due.Count == 0) return;

        var managers = await directory.GetAsync(Policies.ManageStock, ct);
        var sent = 0;
        foreach (var e in due)
            foreach (var m in managers)
            {
                var receipt = await notifications.SendAsync(new NotificationRequest
                {
                    TemplateKey = NotificationTemplateKeys.EquipmentMaintenanceDue,
                    Recipient = NotificationRecipient.ForUser(m.Id, m.Name, m.Email, null),
                    Variables = new Dictionary<string, string>
                    {
                        ["EquipmentName"] = $"{e.Name} ({e.Code})",
                        ["DueDate"] = e.NextMaintenanceDue!.Value.ToString("dd/MM/yyyy", Fr)
                    },
                    CorrelationId = $"equipment:{e.Id}:maintenance:{e.NextMaintenanceDue.Value:yyyyMMdd}:{m.Id}"
                }, ct);
                if (receipt.Queued) sent++;
            }

        logger.LogInformation("{Count} équipement(s) à entretenir, {Sent} alerte(s) mise(s) en file.", due.Count, sent);
    }
}
