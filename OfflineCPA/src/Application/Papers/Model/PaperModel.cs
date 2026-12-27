using Domain.Enums;

namespace Application.Papers.Model;

/// <summary>
/// The neutral document model every paper reader produces. It carries no raw
/// bytes and no file path; every text is already masked by the caller before
/// the model is stored or shown. Positions are page, line or row, and column.
/// </summary>
public sealed record PaperDocument(
    PaperFormat Format,
    IReadOnlyList<PaperLine> Lines,
    IReadOnlyList<PaperTable> Tables,
    IReadOnlyList<string> Warnings)
{
    public int PageCount { get; init; }

    /// <summary>BG-286: skipped lines a person typed in as rows. Kept with the paper, so a restart keeps them.</summary>
    public IReadOnlyList<HandRow> HandRows { get; init; } = Array.Empty<HandRow>();
}

/// <summary>
/// One skipped line, typed in by a person. <paramref name="Amount"/> is positive for money in. The row counts
/// only while its line is still skipped: pick a header row above it and the line is read as a row of its own.
/// </summary>
public sealed record HandRow(int Page, int Row, string Text, DateOnly Date, string Description, decimal Amount)
{
    public bool IsFor(IReadOnlyList<PaperCell> line)
        => line.Count > 0 && line[0].Page == Page && line[0].Row == Row && string.Join(" | ", line.Select(c => c.Text)) == Text;

    public static HandRow From(IReadOnlyList<PaperCell> line, DateOnly date, string description, decimal amount)
        => new(line[0].Page, line[0].Row, string.Join(" | ", line.Select(c => c.Text)), date, description, amount);
}

/// <summary>A header or body line above or around a table, such as a statement period.</summary>
public sealed record PaperLine(string Text, int Page, int Line);

/// <summary>One table: header labels plus rows of cells that carry their source position.</summary>
public sealed record PaperTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<PaperCell>> Rows, int Page)
{
    /// <summary>
    /// False when no header line was found and <see cref="Headers"/> holds the labels the reader
    /// made up ("Column 1..N") so a person can still map by the sample value (BG-214). The layout
    /// fingerprint reads this: a made-up label never becomes part of a saved layout's identity.
    /// A model stored before this flag existed has a real header, so the default is true.
    /// </summary>
    public bool HeadersDetected { get; init; } = true;

    /// <summary>True when the columns are the paper's own lines, side by side (BG-280). Never stored.</summary>
    public bool FromLines { get; init; }

    /// <summary>Rows above the header that are not in <see cref="Rows"/>, kept so they can be listed.</summary>
    public IReadOnlyList<IReadOnlyList<PaperCell>> SkippedAbove { get; init; } = Array.Empty<IReadOnlyList<PaperCell>>();

    /// <summary>Opening, closing and other balance lines: listed for the person, never read as rows.</summary>
    public IReadOnlyList<IReadOnlyList<PaperCell>> BalanceLines { get; init; } = Array.Empty<IReadOnlyList<PaperCell>>();
}

public sealed record PaperCell(string Text, int Page, int Row, int Column);
