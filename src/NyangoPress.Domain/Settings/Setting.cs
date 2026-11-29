using NyangoPress.Domain.Common;

namespace NyangoPress.Domain.Settings;

/// <summary>Réglage de l'entreprise (SET-01) : une ligne par clé et par succursale. Les clés valides sont décrites dans SettingDefinitions.</summary>
public class Setting : BaseEntity
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}
