using FluentValidation;

namespace NyangoPress.Application.Settings;

public static class SettingTypes
{
    public const string Text = "string";
    public const string Int = "int";
    public const string Decimal = "decimal";
    public const string Bool = "bool";
}

/// <summary>Clés de réglages connues. Pour en ajouter une : constante + ligne dans SettingDefinitions.All, par PR relue par Dev 1.</summary>
public static class SettingKeys
{
    public const string CompanyName = "company.name";
    public const string CompanyPhone = "company.phone";
    public const string CompanyEmail = "company.email";
    public const string CompanyAddress = "company.address";
    public const string CompanyLogo = "company.logo";
    public const string CurrencyCode = "currency.code";
    public const string TaxRate = "tax.rate";
    public const string TicketFooter = "ticket.footer";
    public const string UnclaimedDays = "orders.unclaimedDays";
}

public sealed record SettingDefinition(
    string Key,
    string Category,
    string Label,
    string Type,
    string Default,
    decimal? Min = null,
    decimal? Max = null,
    bool ReadOnly = false);

public static class SettingDefinitions
{
    public static readonly IReadOnlyList<SettingDefinition> All =
    [
        new(SettingKeys.CompanyName, "Entreprise", "Nom de l'entreprise", SettingTypes.Text, "NyangoPress"),
        new(SettingKeys.CompanyPhone, "Entreprise", "Téléphone", SettingTypes.Text, string.Empty),
        new(SettingKeys.CompanyEmail, "Entreprise", "E-mail", SettingTypes.Text, string.Empty),
        new(SettingKeys.CompanyAddress, "Entreprise", "Adresse", SettingTypes.Text, string.Empty),
        new(SettingKeys.CompanyLogo, "Entreprise", "Logo", SettingTypes.Text, string.Empty, ReadOnly: true),
        new(SettingKeys.CurrencyCode, "Finance", "Devise (code)", SettingTypes.Text, "XAF"),
        new(SettingKeys.TaxRate, "Finance", "TVA (%)", SettingTypes.Decimal, "0", Min: 0, Max: 100),
        new(SettingKeys.TicketFooter, "Documents", "Message en bas du ticket", SettingTypes.Text, "Merci de votre confiance."),
        new(SettingKeys.UnclaimedDays, "Commandes", "Jours avant article non réclamé", SettingTypes.Int, "30", Min: 1, Max: 365),
    ];

    public static SettingDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);
}

public sealed record SettingDto(string Key, string Category, string Label, string Type, string Value, bool IsDefault, bool ReadOnly);

public sealed record UpdateSettingsRequest(Dictionary<string, string?> Values);

public sealed record PublicCompanyInfo(string Name, string Phone, string Email, string Address, string CurrencyCode, bool HasLogo);

public sealed record StoredFile(Stream Content, string ContentType);

public sealed class UpdateSettingsRequestValidator : AbstractValidator<UpdateSettingsRequest>
{
    public UpdateSettingsRequestValidator()
    {
        RuleFor(x => x.Values)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(v => v.Count <= 50).WithMessage("50 réglages maximum par envoi.");

        RuleForEach(x => x.Values)
            .Must(kv => kv.Key.Length <= 100 && (kv.Value?.Length ?? 0) <= 1000)
            .WithMessage("Clé (100 caractères) ou valeur (1000 caractères) trop longue.");
    }
}

/// <summary>
/// Lecture des réglages pour tous les modules (contrat Dev 1). Retourne la valeur enregistrée ou la valeur par défaut.
/// Exemple : <c>var jours = await settings.GetIntAsync(SettingKeys.UnclaimedDays, ct);</c>
/// </summary>
public interface ISettingsService
{
    Task<string> GetAsync(string key, CancellationToken ct = default);

    Task<int> GetIntAsync(string key, CancellationToken ct = default);

    Task<decimal> GetDecimalAsync(string key, CancellationToken ct = default);

    Task<bool> GetBoolAsync(string key, CancellationToken ct = default);
}
