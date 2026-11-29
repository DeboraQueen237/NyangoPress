using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NyangoPress.Application.Common;
using NyangoPress.Domain.Settings;

namespace NyangoPress.Application.Settings;

/// <summary>
/// Réglages de l'entreprise (SET-01). Les modifications sont journalisées automatiquement par l'intercepteur d'audit
/// (ancienne et nouvelle valeur). Le logo passe par IFileStorage : seul le chemin relatif est stocké.
/// </summary>
public sealed class SettingsService(IAppDbContext db, ICurrentUser currentUser, IFileStorage storage) : ISettingsService
{
    public async Task<string> GetAsync(string key, CancellationToken ct = default)
    {
        var definition = SettingDefinitions.Find(key)
                         ?? throw new ArgumentException($"Réglage inconnu : {key}", nameof(key));

        var branch = currentUser.BranchId;
        var stored = await db.Set<Setting>()
            .AsNoTracking()
            .Where(s => s.BranchId == branch && s.Key == key)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);

        return stored ?? definition.Default;
    }

    public async Task<int> GetIntAsync(string key, CancellationToken ct = default) =>
        int.Parse(await GetAsync(key, ct), CultureInfo.InvariantCulture);

    public async Task<decimal> GetDecimalAsync(string key, CancellationToken ct = default) =>
        decimal.Parse(await GetAsync(key, ct), CultureInfo.InvariantCulture);

    public async Task<bool> GetBoolAsync(string key, CancellationToken ct = default) =>
        bool.Parse(await GetAsync(key, ct));

    public async Task<IReadOnlyList<SettingDto>> GetAllAsync(CancellationToken ct)
    {
        var stored = await LoadStoredAsync(ct);

        return SettingDefinitions.All
            .Select(d => new SettingDto(
                d.Key,
                d.Category,
                d.Label,
                d.Type,
                stored.TryGetValue(d.Key, out var value) ? value : d.Default,
                !stored.ContainsKey(d.Key),
                d.ReadOnly))
            .ToList();
    }

    public async Task<Result<IReadOnlyList<SettingDto>>> UpdateAsync(UpdateSettingsRequest request, CancellationToken ct)
    {
        var normalized = new Dictionary<string, string>();
        var errors = new List<string>();

        foreach (var (key, raw) in request.Values)
        {
            var definition = SettingDefinitions.Find(key);
            if (definition is null)
            {
                errors.Add($"{key} : réglage inconnu.");
                continue;
            }

            if (definition.ReadOnly)
            {
                errors.Add($"{definition.Label} : non modifiable ici.");
                continue;
            }

            var (error, value) = Validate(definition, (raw ?? string.Empty).Trim());
            if (error is not null)
            {
                errors.Add($"{definition.Label} : {error}");
                continue;
            }

            normalized[key] = value;
        }

        if (errors.Count > 0)
        {
            return Error.Validation("Setting.Invalid", string.Join(" ", errors));
        }

        foreach (var (key, value) in normalized)
        {
            await UpsertAsync(key, value, ct);
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(await GetAllAsync(ct));
    }

    public async Task<PublicCompanyInfo> GetPublicInfoAsync(CancellationToken ct)
    {
        var stored = await LoadStoredAsync(ct);

        string Value(string key) =>
            stored.TryGetValue(key, out var v) ? v : SettingDefinitions.Find(key)!.Default;

        return new PublicCompanyInfo(
            Value(SettingKeys.CompanyName),
            Value(SettingKeys.CompanyPhone),
            Value(SettingKeys.CompanyEmail),
            Value(SettingKeys.CompanyAddress),
            Value(SettingKeys.CurrencyCode),
            !string.IsNullOrEmpty(Value(SettingKeys.CompanyLogo)));
    }

    public async Task<Result> SetLogoAsync(Stream content, string contentType, CancellationToken ct)
    {
        if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("Setting.LogoMustBeImage", "Le logo doit être une image (JPEG, PNG ou WebP).");
        }

        var saved = await storage.SaveAsync(content, contentType, "branding", ct);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        var oldPath = await UpsertAsync(SettingKeys.CompanyLogo, saved.Value, ct);
        await db.SaveChangesAsync(ct);

        if (!string.IsNullOrEmpty(oldPath))
        {
            await storage.DeleteAsync(oldPath, ct);
        }

        return Result.Success();
    }

    public async Task<Result<StoredFile>> OpenLogoAsync(CancellationToken ct)
    {
        var path = await GetAsync(SettingKeys.CompanyLogo, ct);
        if (string.IsNullOrEmpty(path))
        {
            return Error.NotFound("Setting.NoLogo", "Aucun logo.");
        }

        var stream = await storage.OpenReadAsync(path, ct);
        if (stream is null)
        {
            return Error.NotFound("Setting.NoLogo", "Aucun logo.");
        }

        var contentType = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        };

        return new StoredFile(stream, contentType);
    }

    private async Task<Dictionary<string, string>> LoadStoredAsync(CancellationToken ct)
    {
        var branch = currentUser.BranchId;
        return await db.Set<Setting>()
            .AsNoTracking()
            .Where(s => s.BranchId == branch)
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
    }

    /// <summary>Crée ou modifie la ligne (sans enregistrer). Retourne l'ancienne valeur.</summary>
    private async Task<string?> UpsertAsync(string key, string value, CancellationToken ct)
    {
        var branch = currentUser.BranchId;
        var setting = await db.Set<Setting>().FirstOrDefaultAsync(s => s.BranchId == branch && s.Key == key, ct);

        if (setting is null)
        {
            db.Set<Setting>().Add(new Setting { Key = key, Value = value, BranchId = branch });
            return null;
        }

        var old = setting.Value;
        setting.Value = value;
        return old;
    }

    private static (string? Error, string Value) Validate(SettingDefinition d, string value)
    {
        switch (d.Type)
        {
            case SettingTypes.Int:
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                {
                    return ("doit être un nombre entier.", value);
                }

                if (d.Min is { } minInt && number < minInt)
                {
                    return ($"minimum {minInt}.", value);
                }

                if (d.Max is { } maxInt && number > maxInt)
                {
                    return ($"maximum {maxInt}.", value);
                }

                return (null, number.ToString(CultureInfo.InvariantCulture));

            case SettingTypes.Decimal:
                if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                {
                    return ("doit être un nombre.", value);
                }

                if (d.Min is { } minDec && amount < minDec)
                {
                    return ($"minimum {minDec}.", value);
                }

                if (d.Max is { } maxDec && amount > maxDec)
                {
                    return ($"maximum {maxDec}.", value);
                }

                return (null, amount.ToString(CultureInfo.InvariantCulture));

            case SettingTypes.Bool:
                return bool.TryParse(value, out var flag)
                    ? (null, flag ? "true" : "false")
                    : ("doit être true ou false.", value);

            default:
                return value.Length > 500 ? ("500 caractères maximum.", value) : (null, value);
        }
    }
}
