using Domain.Enums;

namespace Application.Interfaces;

/// <summary>
/// Port for a statement file importer. An adapter turns one file's content into
/// rows for staging; it never opens a network connection. Row text is raw:
/// the caller masks it before it is stored or logged.
/// </summary>
public interface IStatementImporter
{
    bool SupportsExtension(string extension);

    /// <exception cref="StatementParseException">The file could not be read as a statement.</exception>
    Task<ParsedStatement> ParseAsync(Stream content, CsvColumnMap? map, CancellationToken cancellationToken = default);
}

/// <summary>One statement line. Amount is signed: money in is positive.</summary>
public sealed record ParsedRow(int RowNumber, DateOnly Date, string Description, decimal Amount, decimal? Balance);

/// <summary>
/// Experimental means the reader guessed the layout (PDF). The import use case refuses a PDF until a person
/// confirms its columns and signs; a confirmed import stages its rows as not experimental.
/// </summary>
public sealed record ParsedStatement(IReadOnlyList<ParsedRow> Rows, bool IsExperimental)
{
    /// <summary>CSV only: the map used, with its layout filled in.</summary>
    public CsvColumnMap? AppliedMap { get; init; }

    /// <summary>The header of each column the import reads, with its role (date, description, amount, ...).</summary>
    public IReadOnlyList<ReadColumn> Columns { get; init; } = Array.Empty<ReadColumn>();

    /// <summary>Headers the import reads nothing from. Never dropped silently: the preview names them.</summary>
    public IReadOnlyList<string> NotImported { get; init; } = Array.Empty<string>();

    /// <summary>How many tables the file holds (Word and HTML can hold several).</summary>
    public int TableCount { get; init; } = 1;

    /// <summary>The table that was read.</summary>
    public int TableIndex { get; init; }
}

/// <summary>One header the import reads, and the role it plays.</summary>
public sealed record ReadColumn(string Header, string Role);

/// <summary>CSV header names and sign layout. A null layout asks the importer to guess one.</summary>
public sealed record CsvColumnMap(
    string Date, string Description, string? Amount, string? Debit, string? Credit, string? Balance, string? DateFormat,
    AmountLayout? AmountLayout = null, bool DebitsCarryMinus = false, string? IndicatorColumn = null,
    string? MoneyInMarker = null, string? MoneyOutMarker = null, int? TableIndex = null);

/// <summary>Carries only a row number and a logical column name, never a value from the file.</summary>
public sealed class StatementParseException : Exception
{
    public StatementParseException(int rowNumber, string column)
        : base($"Row {rowNumber}, column '{column}': the value could not be read.")
    {
    }

    /// <param name="reason">A fixed sentence. Never anything read from the file.</param>
    public StatementParseException(string reason) : base(reason)
    {
    }
}
