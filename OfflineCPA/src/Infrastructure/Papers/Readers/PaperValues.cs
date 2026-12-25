using Application.Papers.Headers;
using Application.Papers.Model;
using System.Globalization;
using System.Text.RegularExpressions;

using Application.Papers.Ports;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// Strict, invariant-culture reading of amounts and dates, moved from the old
/// statement importers. When in doubt, reject. Errors name the row only.
/// </summary>
internal static class PaperValues
{
    /// <summary>The one date and amount check every reader hands to the header rule.</summary>
    public static readonly ValueChecks Checks = new(IsDate, IsAmount);

    // Commas are accepted only as thousands separators, so "1,5" never becomes 15.
    private static readonly Regex Number = new(@"^[+-]?(\d{1,3}(,\d{3})+|\d+)?(\.\d+)?$", RegexOptions.Compiled);
    /// <summary>
    /// The column that says which way each line's money went: every filled cell is DR or CR.
    /// Found by what is in it, not its heading ("Description" has "cr" in it). -1 when there is none.
    /// </summary>
    public static int MarkerColumn(PaperTable table)
    {
        for (var i = 0; i < table.Headers.Count; i++)
        {
            var cells = table.Rows.Select(r => i < r.Count ? r[i].Text.Trim().ToUpperInvariant() : string.Empty)
                .Where(c => c.Length > 0).ToList();
            if (cells.Count > 0 && cells.All(c => c is "DR" or "CR")) return i;
        }
        return -1;
    }

    private static readonly string[] DefaultDateFormats = { "yyyy-MM-dd", "M/d/yyyy" };

    public static bool IsAmount(string raw)
    {
        var text = Normalize(raw);
        return text.Length > 0 && text.Any(char.IsAsciiDigit) && Number.IsMatch(text)
               && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
                   | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out _);
    }

    public static bool IsDate(string raw)
        => DateOnly.TryParseExact(raw.Trim(), DefaultDateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _);

    public static decimal Amount(string raw, int row)
    {
        var text = raw.Trim();
        var negative = text.Length > 1 && text[0] == '(' && text[^1] == ')';
        if (negative)
        {
            text = text[1..^1];
        }

        text = text.Replace("$", string.Empty).Trim();
        if (!text.Any(char.IsAsciiDigit) || !Number.IsMatch(text) || (negative && text[0] is '-' or '+')
            || !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
                | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var value)
            || value != decimal.Round(value, 2))
        {
            throw new PaperReadException($"Row {row}: the value could not be read.");
        }

        return negative ? -value : value;
    }

    public static DateOnly Date(string raw, string? format, int row)
        => DateOnly.TryParseExact(raw.Trim(), format is null ? DefaultDateFormats : new[] { format },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new PaperReadException($"Row {row}: the value could not be read.");

    private static string Normalize(string raw)
    {
        var text = raw.Trim();
        if (text.Length > 1 && text[0] == '(' && text[^1] == ')')
        {
            text = text[1..^1];
        }

        return text.Replace("$", string.Empty).Trim();
    }
}
