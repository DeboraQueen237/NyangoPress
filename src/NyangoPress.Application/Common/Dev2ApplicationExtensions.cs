using System.Text;
using NyangoPress.Application.Notifications;
using NyangoPress.Domain.Notifications;

namespace NyangoPress.Application.Common;

public sealed record StoredFileResult(
    string FileName,
    string StoragePath,
    string PublicUrl,
    string ContentType,
    long SizeBytes);

public static class Dev2Result
{
    public static Error ToError(string code, string message)
    {
        if (code.Contains("NotFound", StringComparison.OrdinalIgnoreCase))
            return Error.NotFound(code, message);

        if (code.Contains("Forbidden", StringComparison.OrdinalIgnoreCase))
            return Error.Forbidden(code, message);

        if (code.Contains("Conflict", StringComparison.OrdinalIgnoreCase) ||
            code.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) ||
            code.Contains("Already", StringComparison.OrdinalIgnoreCase) ||
            code.Contains("Occupied", StringComparison.OrdinalIgnoreCase) ||
            code.Contains("BidTooLow", StringComparison.OrdinalIgnoreCase))
            return Error.Conflict(code, message);

        return Error.Validation(code, message);
    }

    public static Result Failure(string code, string message)
        => Result.Failure(ToError(code, message));

    public static Result<T> Failure<T>(string code, string message)
        => Result.Failure<T>(ToError(code, message));
}

internal static class Dev2ApplicationExtensions
{
    public static Task LogAsync(
        this IAuditService auditService,
        string action,
        string entityName,
        Guid entityId,
        object? oldValues,
        object? newValues,
        CancellationToken ct = default)
        => auditService.LogAsync(action, entityName, entityId.ToString(), oldValues, newValues, ct: ct);

    public static async Task<StoredFileResult> SaveBase64ImageAsync(
        this IFileStorage fileStorage,
        string base64OrDataUrl,
        string folder,
        string namePrefix,
        CancellationToken ct = default)
    {
        var contentType = "image/png";
        var base64Payload = base64OrDataUrl;

        if (base64OrDataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var commaIndex = base64OrDataUrl.IndexOf(',');
            if (commaIndex > 5)
            {
                var header = base64OrDataUrl[5..commaIndex];
                var semiIndex = header.IndexOf(';');
                var mime = semiIndex >= 0 ? header[..semiIndex] : header;
                if (!string.IsNullOrWhiteSpace(mime))
                {
                    contentType = mime;
                }

                base64Payload = base64OrDataUrl[(commaIndex + 1)..];
            }
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64Payload);
        }
        catch (FormatException)
        {
            bytes = Encoding.UTF8.GetBytes(base64OrDataUrl);
        }

        await using var stream = new MemoryStream(bytes);
        var saved = await fileStorage.SaveAsync(stream, contentType, folder.Replace('/', '-'), ct);
        if (saved.IsFailure)
        {
            throw new InvalidOperationException(saved.Error.Message);
        }

        var relativePath = saved.Value;
        var fileName = Path.GetFileName(relativePath);
        return new StoredFileResult(fileName, relativePath, $"/api/files/{relativePath}", contentType, bytes.Length);
    }

    public static Task<NotificationReceipt> SendCustomerNotificationAsync(
        this INotificationService notifications,
        string templateKey,
        Guid customerId,
        string customerName,
        string? email,
        string? phone,
        IReadOnlyDictionary<string, string> variables,
        string? correlationId = null,
        NotificationPriority priority = NotificationPriority.Normal,
        CancellationToken ct = default)
        => notifications.SendAsync(
            new NotificationRequest
            {
                TemplateKey = templateKey,
                Recipient = NotificationRecipient.ForCustomer(customerId, customerName, email, phone),
                Variables = variables,
                Priority = priority,
                CorrelationId = correlationId,
            },
            ct);
}
