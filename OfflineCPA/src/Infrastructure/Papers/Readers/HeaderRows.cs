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

        var above = rows.Take(detection.SourceRow).ToList();
        // A line with a date and an amount may be money, so then only the header itself comes out.
        if (above.Any(row => row.Any(c => PaperValues.IsDate(c.Text)) && row.Any(c => PaperValues.IsAmount(c.Text))))
        {
            rows.RemoveAt(detection.SourceRow);
            return new PaperTable(detection.Labels, rows, page);
        }

        rows.RemoveRange(0, detection.SourceRow + 1);
        return new PaperTable(detection.Labels, rows, page)
        {
            SkippedAbove = above.Where(row => row.Any(c => !string.IsNullOrWhiteSpace(c.Text))).ToList()
        };
    }

    /// <summary>Says out loud how many lines were left out, in the CSV reader's words.</summary>
    public static IReadOnlyList<string> Warnings(IEnumerable<PaperTable> tables)
        => tables.Sum(t => t.SkippedAbove.Count) switch
        {
            0 => Array.Empty<string>(),
            1 => new[] { "1 line above the header was skipped." },
            var count => new[] { $"{count} lines above the header were skipped." },
        };
}
