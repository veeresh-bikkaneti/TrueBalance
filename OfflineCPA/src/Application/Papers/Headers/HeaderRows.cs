using Application.Papers.Model;

namespace Application.Papers.Headers;

/// <summary>How a cell is told apart from a label. The reader supplies it, so the rule knows no format.</summary>
public sealed record ValueChecks(Func<string, bool> IsDate, Func<string, bool> IsAmount)
{
    public bool ReadsAsValue(string cell) => IsDate(cell) || IsAmount(cell);
}

/// <summary>The one header rule. A reader only extracts rows of cells and hands them here.</summary>
public static class HeaderRows
{
    /// <summary>
    /// Turns a grid of cells into a table. <paramref name="loose"/> are lines outside the grid: those above
    /// the header (or above the grid, when none is found) are listed as skipped.
    /// </summary>
    public static PaperTable ToTable(IReadOnlyList<IReadOnlyList<PaperCell>> rows, int page, ValueChecks checks,
        IReadOnlyList<PaperCell>? loose = null, bool headerMayStandAlone = false)
    {
        // A lone row is data, unless the format says a header with nothing under it is still a header.
        var detection = rows.Count < 2 && !headerMayStandAlone ? HeaderDetection.None : Detect(rows, checks);
        var top = detection.Found ? rows[detection.SourceRow] : rows.FirstOrDefault();
        var table = detection.Found
            ? Cut(rows, detection.SourceRow, detection.Labels, page, checks)
            : Unlabelled(rows, page);
        if (loose is null || top is null) return table;

        var above = loose.Where(line => line.Row < top[0].Row).Select(line => (IReadOnlyList<PaperCell>)new[] { line });
        return table with { SkippedAbove = above.Concat(table.SkippedAbove).OrderBy(row => row[0].Row).ToList() };
    }

    /// <summary>The header among the rows; <see cref="HeaderDetection.SourceRow"/> is its index in them.</summary>
    public static HeaderDetection Detect(IReadOnlyList<IReadOnlyList<PaperCell>> rows, ValueChecks checks)
        => HeaderDetector.Detect(
            rows.Select((cells, i) => new HeaderCandidate(cells.Select(c => c.Text).ToList(), i)).ToList(),
            checks.ReadsAsValue,
            HeaderDetectionLimits.Default);

    /// <summary>A table with no header found: every row is data and the columns are numbered.</summary>
    public static PaperTable Unlabelled(IReadOnlyList<IReadOnlyList<PaperCell>> rows, int page)
    {
        var width = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
        return new PaperTable(HeaderDetector.ColumnLabels(width), rows, page) { HeadersDetected = false };
    }

    /// <summary>
    /// The one rule for the lines above a found header. A line with a date and an amount may be money:
    /// then every line above that holds a date or an amount stays data. All other text is listed as skipped,
    /// each line as one whole cell: cut into columns, a number could slip past the masking.
    /// </summary>
    public static PaperTable Cut(IReadOnlyList<IReadOnlyList<PaperCell>> rows, int headerRow,
        IReadOnlyList<string> labels, int page, ValueChecks checks)
    {
        var above = rows.Take(headerRow).ToList();
        var kept = above.Any(row => HoldsMoneyLine(row, checks))
            ? above.Where(row => row.Any(c => checks.ReadsAsValue(c.Text))).ToList()
            : new();
        var skipped = above.Except(kept)
            .Where(row => row.Any(c => !string.IsNullOrWhiteSpace(c.Text)))
            .Select(row => (IReadOnlyList<PaperCell>)new[]
            {
                row[0] with
                {
                    Text = string.Join(' ', row.Where(c => !string.IsNullOrWhiteSpace(c.Text)).Select(c => c.Text.Trim())),
                    Column = 0,
                },
            })
            .ToList();

        return new PaperTable(labels, kept.Concat(rows.Skip(headerRow + 1)).ToList(), page) { SkippedAbove = skipped };
    }

    public static bool HoldsMoneyLine(IReadOnlyList<PaperCell> row, ValueChecks checks)
        => row.Any(c => checks.IsDate(c.Text)) && row.Any(c => checks.IsAmount(c.Text));

    /// <summary>Says out loud how many lines were left out.</summary>
    public static IReadOnlyList<string> Warnings(IEnumerable<PaperTable> tables)
        => tables.Sum(t => t.SkippedAbove.Count) switch
        {
            0 => Array.Empty<string>(),
            1 => new[] { "1 line above the header was skipped." },
            var count => new[] { $"{count} lines above the header were skipped." },
        };
}
