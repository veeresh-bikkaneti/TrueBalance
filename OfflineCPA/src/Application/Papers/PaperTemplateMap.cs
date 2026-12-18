using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Enums;

namespace Application.Papers;

/// <summary>
/// One field's mapping inside a template: a column index, a header name
/// (migrated CSV profiles), a fixed-width range, or null when the paper does
/// not carry the field.
/// </summary>
public sealed record FieldMapEntry(int? Column = null, string? Header = null, string? Range = null)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyDictionary<string, FieldMapEntry?> ParseFieldMap(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, FieldMapEntry?>();
        return JsonSerializer.Deserialize<Dictionary<string, FieldMapEntry?>>(json, JsonOptions)
               ?? new Dictionary<string, FieldMapEntry?>();
    }

    public static string ToJson(IReadOnlyDictionary<string, FieldMapEntry?> map)
        => JsonSerializer.Serialize(map, JsonOptions);

    /// <summary>Resolves the entry to a column index against the table's headers, or null.</summary>
    public int? ResolveColumn(IReadOnlyList<string> headers)
    {
        if (Column is { } c) return c >= 0 && c < headers.Count ? c : null;
        if (Header is { } h)
        {
            for (var i = 0; i < headers.Count; i++)
                if (string.Equals(headers[i].Trim(), h.Trim(), StringComparison.OrdinalIgnoreCase))
                    return i;
        }
        return null;
    }
}

/// <summary>The kind's options a person confirmed with the template.</summary>
public sealed record PaperOptions(
    string? DateStyle,
    string? AmountLayout,
    bool DebitsCarryMinus,
    string? MoneyInMarker,
    string? MoneyOutMarker,
    string? BalanceMeaning)
{
    public static readonly PaperOptions Default = new(null, "Signed", false, null, null, "FromAccountType");

    public static PaperOptions Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Default;
        try
        {
            return JsonSerializer.Deserialize<PaperOptions>(json, FieldMapEntry.JsonOptions) ?? Default;
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, FieldMapEntry.JsonOptions);

    public AmountLayout Layout => Enum.TryParse<AmountLayout>(AmountLayout, out var l) ? l : Domain.Enums.AmountLayout.Signed;

    public BalanceMeaning Meaning => Enum.TryParse<BalanceMeaning>(BalanceMeaning, out var m) ? m : Domain.Enums.BalanceMeaning.FromAccountType;
}

/// <summary>Helpers shared by the paper pipeline: format from extension, masked model serialization.</summary>
public static class Papers
{
    public static PaperFormat? FormatFromExtension(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => PaperFormat.Pdf,
        ".docx" => PaperFormat.Word,
        ".html" or ".htm" => PaperFormat.Html,
        ".txt" => PaperFormat.Text,
        ".csv" => PaperFormat.Csv,
        ".ofx" or ".qfx" => PaperFormat.Ofx,
        _ => null
    };

    public static string ExtensionOf(PaperFormat format) => format switch
    {
        PaperFormat.Pdf => ".pdf",
        PaperFormat.Word => ".docx",
        PaperFormat.Html => ".html",
        PaperFormat.Text => ".txt",
        PaperFormat.Csv => ".csv",
        PaperFormat.Ofx => ".ofx",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static readonly JsonSerializerOptions ModelJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Stored masked models write the same camelCase enum names the wire uses (BG-134).
        // Enum reads are case-insensitive, so models stored with the old PascalCase
        // names still open.
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string SerializeModel(Model.PaperDocument document)
        => JsonSerializer.Serialize(document, ModelJsonOptions);

    public static Model.PaperDocument? DeserializeModel(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<Model.PaperDocument>(json, ModelJsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
