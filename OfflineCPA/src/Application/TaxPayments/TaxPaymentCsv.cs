using System.Globalization;
using Application.Csv;

namespace Application.TaxPayments;

/// <summary>The tax payment export (TD-038). Every amount here is entered by you, not calculated.</summary>
public static class TaxPaymentCsv
{
    public static string Build(TaxPaymentOverview overview)
    {
        var lines = new List<string>
        {
            Line("Tax year", overview.TaxYear.ToString(CultureInfo.InvariantCulture)),
            Line("Books", overview.BooksKind),
            Line("Note", "Entered by you, not calculated"),
            string.Empty,
            Line("Date paid", "Quarter", "Who", "Shareholder", "Federal or state", "Type", "Amount", "Confirmation", "Entry", "Counted amount"),
        };
        foreach (var p in overview.Payments)
        {
            lines.Add(Line(
                p.DatePaid.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                p.Quarter?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                p.Who,
                p.ShareholderName ?? string.Empty,
                p.Federal ? "Federal" : p.StateName ?? string.Empty,
                p.Type,
                p.Amount.ToString("0.00", CultureInfo.InvariantCulture),
                p.Confirmation ?? string.Empty,
                p.EntryReversed ? "reversed" : p.EntryMode,
                (p.EntryReversed ? 0m : p.Amount).ToString("0.00", CultureInfo.InvariantCulture)));
        }
        return string.Join("\r\n", lines) + "\r\n";
    }

    private static string Line(params string[] cells) => string.Join(",", cells.Select(CsvCell.Escape));
}
