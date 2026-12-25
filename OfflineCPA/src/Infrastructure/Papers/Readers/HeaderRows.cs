using Application.Papers.Headers;
using Application.Papers.Model;

namespace Infrastructure.Papers.Readers;

/// <summary>Turns a reader's grid of cells into a table, using the one shared header rule.</summary>
internal static class HeaderRows
{
    public static PaperTable ToTable(List<IReadOnlyList<PaperCell>> rows, int page)
    {
        // A lone row is data: there is nothing under it for a header to name.
        var detection = rows.Count < 2
            ? HeaderDetection.None
            : HeaderDetector.Detect(
                rows.Select((cells, i) => new HeaderCandidate(cells.Select(c => c.Text).ToList(), i)).ToList(),
                cell => PaperValues.IsAmount(cell) || PaperValues.IsDate(cell),
                HeaderDetectionLimits.Csv);
        if (!detection.Found)
        {
            var width = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
            return new PaperTable(HeaderDetector.ColumnLabels(width), rows, page) { HeadersDetected = false };
        }

        return Cut(rows, detection.SourceRow, detection.Labels, page);
    }

    /// <summary>
    /// The one rule for the lines above a found header. A line with a date and an amount may be money:
    /// then every line above that holds a date or an amount stays data. All other text is listed as skipped.
    /// </summary>
    public static PaperTable Cut(
        List<IReadOnlyList<PaperCell>> rows, int headerRow, IReadOnlyList<string> labels, int page)
    {
        var above = rows.Take(headerRow).ToList();
        var kept = above.Any(HoldsMoneyLine) ? above.Where(row => !IsPlain(row)).ToList() : new();
        var skipped = above.Except(kept).Where(row => row.Any(c => !string.IsNullOrWhiteSpace(c.Text))).ToList();

        rows.RemoveRange(0, headerRow + 1);
        rows.InsertRange(0, kept);
        return new PaperTable(labels, rows, page) { SkippedAbove = skipped };
    }

    public static bool HoldsMoneyLine(IReadOnlyList<PaperCell> row)
        => row.Any(c => PaperValues.IsDate(c.Text)) && row.Any(c => PaperValues.IsAmount(c.Text));

    /// <summary>A line with no date and no amount in it: a title, an address, a heading.</summary>
    public static bool IsPlain(IReadOnlyList<PaperCell> row)
        => !row.Any(c => PaperValues.IsDate(c.Text) || PaperValues.IsAmount(c.Text));

    /// <summary>Says out loud how many lines were left out, in the CSV reader's words.</summary>
    public static IReadOnlyList<string> Warnings(IEnumerable<PaperTable> tables)
        => tables.Sum(t => t.SkippedAbove.Count) switch
        {
            0 => Array.Empty<string>(),
            1 => new[] { "1 line above the header was skipped." },
            var count => new[] { $"{count} lines above the header were skipped." },
        };
}
