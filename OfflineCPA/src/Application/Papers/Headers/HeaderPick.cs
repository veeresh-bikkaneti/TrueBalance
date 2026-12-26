using Application.Papers.Model;

namespace Application.Papers.Headers;

/// <summary>One line the person can look at while picking the header. A line kept as one piece of text cannot name columns.</summary>
public sealed record HeaderChoice(IReadOnlyList<string> Cells, bool CanPick);

/// <summary>
/// BG-283: the person says which row names the columns. It works on the stored, masked table, so it is the
/// same for every file format and never reads the original again.
/// </summary>
public static class HeaderPick
{
    private const int MinLabelCells = 2;
    private const int Shown = 20;

    /// <summary>The first lines of the table in file order, and which one is the header now (-1 when none is).</summary>
    public static (IReadOnlyList<HeaderChoice> Lines, int Current) Choices(PaperTable table)
        => (Lines(table).Take(Shown).Select(row => new HeaderChoice(row.Select(c => c.Text).ToList(), CanName(row))).ToList(),
            table.HeadersDetected ? table.SkippedAbove.Count : -1);

    /// <summary>The same table with another line as its header. The lines above it are skipped; none is lost.</summary>
    /// <returns>Null when that line cannot name the columns.</returns>
    public static PaperTable? Pick(PaperTable table, int line)
    {
        var lines = Lines(table);
        if (line < 0 || line >= Math.Min(lines.Count, Shown) || !CanName(lines[line])) return null;
        var rows = lines.Skip(line + 1).ToList();
        var labels = lines[line].Select(c => c.Text.Trim()).ToList();
        // A column the picked row leaves without a name can still be mapped by its sample value.
        var width = rows.Count == 0 ? labels.Count : Math.Max(labels.Count, rows.Max(r => r.Count));
        var names = HeaderDetector.ColumnLabels(width).Select((made, i) => i < labels.Count && labels[i].Length > 0 ? labels[i] : made).ToList();
        return table with { Headers = names, Rows = rows, HeadersDetected = true, SkippedAbove = lines.Take(line).ToList() };
    }

    private static List<IReadOnlyList<PaperCell>> Lines(PaperTable table)
    {
        var lines = table.SkippedAbove.ToList();
        var at = table.Rows.Count > 0 && table.Rows[0].Count > 0 ? Math.Max(table.Rows[0][0].Row - 1, 0) : 0;
        if (table.HeadersDetected)
            lines.Add(table.Headers.Select((label, i) => new PaperCell(label, table.Page, at, i)).ToList());
        lines.AddRange(table.Rows);
        return lines;
    }

    private static bool CanName(IReadOnlyList<PaperCell> row)
        => row.Count(c => !string.IsNullOrWhiteSpace(c.Text)) >= MinLabelCells;
}
