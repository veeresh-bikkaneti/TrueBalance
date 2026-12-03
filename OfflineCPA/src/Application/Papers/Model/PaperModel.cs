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
}

/// <summary>A header or body line above or around a table, such as a statement period.</summary>
public sealed record PaperLine(string Text, int Page, int Line);

/// <summary>One table: header labels plus rows of cells that carry their source position.</summary>
public sealed record PaperTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<PaperCell>> Rows, int Page);

public sealed record PaperCell(string Text, int Page, int Row, int Column);
