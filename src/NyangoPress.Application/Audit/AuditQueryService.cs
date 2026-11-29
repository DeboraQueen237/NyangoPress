using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Domain.Audit;

namespace NyangoPress.Application.Audit;

public sealed record AuditQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    Guid? UserId = null,
    string? Action = null,
    string? EntityName = null,
    string? EntityId = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 50);

public sealed record AuditLogListItem(
    Guid Id,
    DateTimeOffset At,
    Guid? UserId,
    string? UserName,
    string? IpAddress,
    string Action,
    string? EntityName,
    string? EntityId);

public sealed record AuditLogDetails(
    Guid Id,
    DateTimeOffset At,
    Guid? UserId,
    string? UserName,
    string? IpAddress,
    string Action,
    string? EntityName,
    string? EntityId,
    string? OldValues,
    string? NewValues);

public sealed record ExportedFile(byte[] Content, string FileName, bool Truncated);

/// <summary>
/// Consultation du journal d'audit (AUD-01), réservée aux administrateurs. Le journal est en lecture seule.
/// L'export CSV est lui-même journalisé et neutralise les formules (injection CSV dans Excel).
/// </summary>
public sealed class AuditQueryService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit)
{
    private const int MaxExportRows = 20_000;

    public async Task<PagedResult<AuditLogListItem>> ListAsync(AuditQuery q, CancellationToken ct)
    {
        var (page, size) = PagedResult<AuditLogListItem>.Normalize(q.Page, q.PageSize);
        var query = Filter(q);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(a => a.At)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        var items = rows
            .Select(a => new AuditLogListItem(a.Id, a.At, a.UserId, a.UserName, a.IpAddress, a.Action, a.EntityName, a.EntityId))
            .ToList();

        return new PagedResult<AuditLogListItem>(items, page, size, total);
    }

    public async Task<Result<AuditLogDetails>> GetAsync(Guid id, CancellationToken ct)
    {
        var branch = currentUser.BranchId;
        var a = await db.Set<AuditLog>()
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && (x.BranchId == branch || x.BranchId == null), ct);

        return a is null
            ? Error.NotFound("Audit.NotFound", "Ligne d'audit introuvable.")
            : new AuditLogDetails(a.Id, a.At, a.UserId, a.UserName, a.IpAddress, a.Action, a.EntityName, a.EntityId, a.OldValues, a.NewValues);
    }

    /// <summary>Liste des actions connues, pour remplir un filtre déroulant.</summary>
    public async Task<IReadOnlyList<string>> ActionsAsync(CancellationToken ct)
    {
        var branch = currentUser.BranchId;
        return await db.Set<AuditLog>()
            .AsNoTracking()
            .Where(a => a.BranchId == branch || a.BranchId == null)
            .Select(a => a.Action)
            .Distinct()
            .OrderBy(a => a)
            .Take(500)
            .ToListAsync(ct);
    }

    public async Task<ExportedFile> ExportCsvAsync(AuditQuery q, CancellationToken ct)
    {
        var rows = await Filter(q)
            .OrderByDescending(a => a.At)
            .ThenByDescending(a => a.Id)
            .Take(MaxExportRows + 1)
            .ToListAsync(ct);

        var truncated = rows.Count > MaxExportRows;
        if (truncated)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var sb = new StringBuilder();
        sb.Append("Date (UTC);Utilisateur;Id utilisateur;Adresse IP;Action;Entité;Id entité;Anciennes valeurs;Nouvelles valeurs\r\n");

        foreach (var a in rows)
        {
            sb.Append(CsvCell(a.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))).Append(';')
                .Append(CsvCell(a.UserName)).Append(';')
                .Append(CsvCell(a.UserId?.ToString())).Append(';')
                .Append(CsvCell(a.IpAddress)).Append(';')
                .Append(CsvCell(a.Action)).Append(';')
                .Append(CsvCell(a.EntityName)).Append(';')
                .Append(CsvCell(a.EntityId)).Append(';')
                .Append(CsvCell(a.OldValues)).Append(';')
                .Append(CsvCell(a.NewValues)).Append("\r\n");
        }

        await audit.LogAsync(
            "Audit.Exported",
            newValues: new { Rows = rows.Count, Truncated = truncated, q.From, q.To, q.UserId, q.Action, q.EntityName, q.EntityId, q.Search },
            ct: ct);

        // Le BOM UTF-8 permet à Excel d'afficher correctement les accents.
        var content = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        var fileName = $"audit-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv";

        return new ExportedFile(content, fileName, truncated);
    }

    /// <summary>
    /// Cellule CSV entre guillemets. Une valeur qui commence par = + - @ tabulation ou retour chariot est précédée d'une
    /// apostrophe pour qu'Excel ne l'exécute jamais comme une formule.
    /// </summary>
    public static string CsvCell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        var text = value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private IQueryable<AuditLog> Filter(AuditQuery q)
    {
        var branch = currentUser.BranchId;
        var query = db.Set<AuditLog>()
            .AsNoTracking()
            .Where(a => a.BranchId == branch || a.BranchId == null);

        // PostgreSQL n'accepte que des dates en UTC.
        if (q.From is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            query = query.Where(a => a.At >= fromUtc);
        }

        if (q.To is { } to)
        {
            var toUtc = to.ToUniversalTime();
            query = query.Where(a => a.At <= toUtc);
        }

        if (q.UserId is { } userId)
        {
            query = query.Where(a => a.UserId == userId);
        }

        if (!string.IsNullOrWhiteSpace(q.Action))
        {
            var action = q.Action.Trim();
            query = query.Where(a => a.Action.StartsWith(action));
        }

        if (!string.IsNullOrWhiteSpace(q.EntityName))
        {
            var entityName = q.EntityName.Trim();
            query = query.Where(a => a.EntityName == entityName);
        }

        if (!string.IsNullOrWhiteSpace(q.EntityId))
        {
            var entityId = q.EntityId.Trim();
            query = query.Where(a => a.EntityId == entityId);
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            s = (s.Length > 100 ? s[..100] : s).ToLower();
            query = query.Where(a => a.Action.ToLower().Contains(s)
                                     || (a.UserName != null && a.UserName.ToLower().Contains(s))
                                     || (a.EntityId != null && a.EntityId.Contains(s)));
        }

        return query;
    }
}
