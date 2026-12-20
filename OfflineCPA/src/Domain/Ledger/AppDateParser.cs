using System.Globalization;

namespace Domain.Ledger;

/// <summary>
/// BG-157: one date parser for every write path. Accepts yyyy-MM-dd (ISO) and the
/// app's display format M/d/yyyy. Anything else is a visible error naming the field.
/// Never a silent parse, never a culture-dependent guess.
/// </summary>
public static class AppDateParser
{
    private static readonly string[] Formats = { "yyyy-MM-dd", "M/d/yyyy" };

    /// <summary>Parses a date the user typed. Returns null when the text is not a known format.</summary>
    public static DateOnly? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateOnly.TryParseExact(text.Trim(), Formats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    /// <summary>Parses a date or throws a plain error naming the field.</summary>
    public static DateOnly Parse(string? text, string fieldName)
        => TryParse(text)
           ?? throw new LedgerRuleException($"The {fieldName} is not a readable date. Use yyyy-MM-dd or M/d/yyyy.");
}
