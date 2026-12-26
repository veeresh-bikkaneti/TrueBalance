using System.Globalization;

namespace Infrastructure.Papers.Kinds;

/// <summary>Small parsers shared by the paper kinds. Invariant culture, decimal money, miles to one decimal.</summary>
public static class KindParsing
{
    /// <summary>"1 trip", "2 trips".</summary>
    public static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    private static readonly System.Text.RegularExpressions.Regex TotalLabel = new(
        @"^\s*(sub-?total|(grand )?totals?)\s*:?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>A total line sums the rows above it: it has no date of its own and one cell says "Total".</summary>
    public static bool IsTotalRow(IReadOnlyList<Application.Papers.Model.PaperCell> row, string date)
        => (string.IsNullOrWhiteSpace(date) || TotalLabel.IsMatch(date)) && row.Any(c => TotalLabel.IsMatch(c.Text));

    /// <summary>Parses a plain number (miles, odometer). Parentheses mean negative.</summary>
    public static bool NumberTryParse(string? text, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        var negative = t.StartsWith('(') && t.EndsWith(')');
        if (negative) t = t[1..^1];
        if (!decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out value)) return false;
        if (negative) value = -value;
        return true;
    }

    public static bool YesNo(string? text, out bool yes)
    {
        yes = false;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().ToLowerInvariant();
        if (t is "yes" or "y" or "true" or "1") { yes = true; return true; }
        if (t is "no" or "n" or "false" or "0") { yes = false; return true; }
        return false;
    }

    public static bool IsPersonal(string? purpose, string? personalFlag)
    {
        if (!string.IsNullOrWhiteSpace(purpose)
            && string.Equals(purpose.Trim(), "personal", StringComparison.OrdinalIgnoreCase))
            return true;
        return YesNo(personalFlag, out var flag) && flag;
    }
}
