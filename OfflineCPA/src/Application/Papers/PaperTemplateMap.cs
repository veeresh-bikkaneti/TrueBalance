using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Enums;
using Domain.Ledger;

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

    /// <summary>
    /// BG-245: the words the map screen shows for each layout. A template saved before the
    /// screen sent code names carries these labels, and they still resolve to the layout the
    /// person picked; the screen and this list must stay in step.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Domain.Enums.AmountLayout> LabelLayouts =
        new Dictionary<string, Domain.Enums.AmountLayout>(StringComparer.OrdinalIgnoreCase)
        {
            ["One signed amount"] = Domain.Enums.AmountLayout.Signed,
            ["One signed amount, signs swapped"] = Domain.Enums.AmountLayout.SignedReversed,
            ["Separate debit and credit columns"] = Domain.Enums.AmountLayout.DebitCredit,
            ["Amount plus a plus or minus sign"] = Domain.Enums.AmountLayout.Indicator
        };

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

    /// <summary>
    /// BG-245: the layout the person picked, or a plain-sentence refusal. A code name parses
    /// (case-insensitively, so camelCase wire names still read), a stored map-screen label
    /// resolves to the layout it words, and anything else is refused here — never silently
    /// read as Signed. No layout stored keeps the Signed default.
    /// </summary>
    public Domain.Enums.AmountLayout Layout => ResolveLayout(AmountLayout);

    private static Domain.Enums.AmountLayout ResolveLayout(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return Domain.Enums.AmountLayout.Signed;
        if (Enum.TryParse<Domain.Enums.AmountLayout>(stored.Trim(), ignoreCase: true, out var parsed))
            return parsed;
        if (LabelLayouts.TryGetValue(stored.Trim(), out var labeled))
            return labeled;
        throw new LedgerRuleException(
            "That amount layout is not supported. Open the paper's layout and pick the amount layout again.");
    }

    /// <summary>BG-245: the save gate. An option set that cannot resolve is refused before it is stored.</summary>
    public void EnsureSupported() => _ = Layout;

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

    /// <summary>The stored paper as its kind reads it. See <see cref="LinesAsColumns"/>.</summary>
    public static Model.PaperDocument? ModelFor(Domain.Entities.PaperRecord paper)
        => DeserializeModel(paper.MaskedModelJson) is { } model ? LinesAsColumns.View(model, paper.KindId) : null;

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
