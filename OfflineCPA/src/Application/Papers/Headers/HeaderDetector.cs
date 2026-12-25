namespace Application.Papers.Headers;

/// <summary>One row or visual line a reader offers as a possible header, with the row it came from.</summary>
public sealed record HeaderCandidate(IReadOnlyList<string> Cells, int SourceRow);

/// <summary>What the detector found. <see cref="SourceRow"/> is -1 when no row reads as a header.</summary>
public sealed record HeaderDetection(IReadOnlyList<string> Labels, int SourceRow)
{
    public static readonly HeaderDetection None = new(Array.Empty<string>(), -1);

    public bool Found => SourceRow >= 0;
}

/// <summary>How far down a reader looks, and how many labelled cells a header row needs.</summary>
public sealed record HeaderDetectionLimits(int ScanRows, int MinLabelCells = 2)
{
    /// <summary>BG-213: a CSV preamble sits above the header, so the first 20 records are read.</summary>
    public static readonly HeaderDetectionLimits Csv = new(20);

    /// <summary>BG-214: a PDF header line sits below the bank name, address and period lines.</summary>
    public static readonly HeaderDetectionLimits Pdf = new(20);
}

/// <summary>
/// The one header detector, shared by the CSV and PDF readers (BG-213, BG-214).
/// A row is a header when it holds two or more labelled cells and no cell that reads as a value.
/// Row 0 wins unless a later row clearly names more fields.
/// A row below row 0 must also name a field the vocabulary knows, so a preamble never wins.
/// Readers pass the value test in, so this class never depends on a format or on a file.
/// </summary>
public static class HeaderDetector
{
    /// <summary>
    /// Returns the header row, or <see cref="HeaderDetection.None"/>. The row whose labels name the
    /// most different fields wins; on a tie the earlier row wins.
    /// </summary>
    public static HeaderDetection Detect(IReadOnlyList<HeaderCandidate> candidates, Func<string, bool> readsAsValue,
        HeaderDetectionLimits limits)
    {
        var scan = Math.Min(limits.ScanRows, candidates.Count);
        if (scan == 0) return HeaderDetection.None;

        // Row 0 is the header when it reads like labels, as it always did: an unfamiliar but real
        // first-row header must keep working. A bank's name or an address reads like labels too, so a
        // later row that names two or more fields, and more than row 0 does, takes its place.
        var first = candidates[0];
        var firstReads = ReadsAsHeader(first.Cells, readsAsValue, limits.MinLabelCells);
        var best = firstReads ? new HeaderDetection(Labels(first.Cells), first.SourceRow) : HeaderDetection.None;
        var bestFields = firstReads ? Labels(first.Cells).Count(HeaderVocabulary.IsKnownLabel) : 0;
        for (var i = 1; i < scan; i++)
        {
            var cells = candidates[i].Cells;
            if (!ReadsAsHeader(cells, readsAsValue, limits.MinLabelCells)) continue;
            var fields = Labels(cells).Count(HeaderVocabulary.IsKnownLabel);
            if (fields < (firstReads ? 2 : 1)) continue;
            if (best.Found && fields <= bestFields) continue;
            best = new HeaderDetection(Labels(cells), candidates[i].SourceRow);
            bestFields = fields;
        }

        return best;
    }

    /// <summary>The labels a table shows when no header row was found: Column 1..N, so a person maps by the sample.</summary>
    public static IReadOnlyList<string> ColumnLabels(int columnCount)
        => Enumerable.Range(1, Math.Max(columnCount, 0)).Select(n => $"Column {n}").ToList();

    private static bool ReadsAsHeader(IReadOnlyList<string> cells, Func<string, bool> readsAsValue, int minLabelCells)
    {
        var nonBlank = cells.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (nonBlank.Count < minLabelCells) return false;
        if (nonBlank.Any(readsAsValue)) return false;
        return nonBlank.All(HeaderVocabulary.LooksLikeLabel);
    }

    private static IReadOnlyList<string> Labels(IReadOnlyList<string> cells) => cells.Select(c => c.Trim()).ToList();
}
