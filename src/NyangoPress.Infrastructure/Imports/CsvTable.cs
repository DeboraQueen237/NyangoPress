using System.Globalization;
using System.Text;

namespace NyangoPress.Infrastructure.Imports;

/// <summary>
/// Lecteur CSV minimal sans dépendance : séparateur « ; » ou « , » détecté sur l'en-tête (Excel FR exporte en « ; »),
/// guillemets doublés, retours à la ligne dans un champ entre guillemets, BOM UTF-8.
/// Les en-têtes sont comparés sans casse ni accents.
/// </summary>
public sealed class CsvTable
{
    public IReadOnlyList<string> Headers { get; }
    /// <summary>(numéro de ligne dans le fichier, valeurs)</summary>
    public IReadOnlyList<(int Line, string[] Values)> Rows { get; }

    private readonly Dictionary<string, int> _index;

    private CsvTable(IReadOnlyList<string> headers, IReadOnlyList<(int, string[])> rows)
    {
        Headers = headers;
        Rows = rows;
        _index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < headers.Count; i++)
            _index.TryAdd(Normalize(headers[i]), i);
    }

    public bool HasColumn(string name) => _index.ContainsKey(Normalize(name));

    public string? Get(string[] row, string column)
        => _index.TryGetValue(Normalize(column), out var i) && i < row.Length && !string.IsNullOrWhiteSpace(row[i])
            ? row[i].Trim()
            : null;

    public static CsvTable Parse(string text, int maxRows = 5000)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var firstLineEnd = text.IndexOfAny(['\r', '\n']);
        var headerLine = firstLineEnd < 0 ? text : text[..firstLineEnd];
        var separator = headerLine.Count(ch => ch == ';') >= headerLine.Count(ch => ch == ',') ? ';' : ',';

        var records = ReadRecords(text, separator).ToList();
        if (records.Count == 0)
            throw new ArgumentException("Fichier vide.");
        if (records.Count - 1 > maxRows)
            throw new ArgumentException($"Fichier trop gros : {maxRows} lignes maximum.");

        var headers = records[0].Values.Select(h => h.Trim()).ToList();
        var rows = records.Skip(1).Where(r => r.Values.Any(v => !string.IsNullOrWhiteSpace(v))).ToList();
        return new CsvTable(headers, rows);
    }

    private static IEnumerable<(int Line, string[] Values)> ReadRecords(string text, char separator)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var recordStartLine = 1;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else { if (c == '\n') line++; field.Append(c); }
                continue;
            }

            switch (c)
            {
                case '"':
                    inQuotes = true;
                    break;
                case '\r':
                    break;
                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    yield return (recordStartLine, fields.ToArray());
                    fields.Clear();
                    line++;
                    recordStartLine = line;
                    break;
                default:
                    if (c == separator) { fields.Add(field.ToString()); field.Clear(); }
                    else field.Append(c);
                    break;
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            yield return (recordStartLine, fields.ToArray());
        }
    }

    /// <summary>Décimal saisi « 2 500,50 » ou « 2500.50 ».</summary>
    public static bool TryParseDecimal(string? value, out decimal result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var cleaned = value.Replace(" ", "").Replace(" ", "").Replace(" ", "").Replace(',', '.');
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
    }

    public static string Normalize(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark && ch != ' ' && ch != '_' && ch != '-')
                sb.Append(ch);
        return sb.ToString();
    }
}
