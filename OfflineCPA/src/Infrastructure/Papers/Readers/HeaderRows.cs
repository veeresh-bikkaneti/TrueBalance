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

        rows.RemoveRange(0, detection.SourceRow + 1);
        return new PaperTable(detection.Labels, rows, page) { HeadersDetected = true };
    }
}
