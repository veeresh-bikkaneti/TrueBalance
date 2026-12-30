using System.Globalization;

namespace Application.Csv;

/// <summary>
/// One CSV cell. A value that starts like a formula gets a single-quote prefix, so a spreadsheet reads it as text
/// (OWASP CSV injection). Plain numbers such as -12.50 stay numeric.
/// </summary>
public static class CsvCell
{
    public static string Escape(string value)
    {
        var cell = StartsLikeFormula(value) ? "'" + value : value;
        return cell.Contains(',') || cell.Contains('"') || cell.Contains('\n') || cell.Contains('\r')
            ? "\"" + cell.Replace("\"", "\"\"") + "\""
            : cell;
    }

    private static bool StartsLikeFormula(string value)
    {
        if (value.Length == 0 || value[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r')) return false;
        return !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
    }
}
