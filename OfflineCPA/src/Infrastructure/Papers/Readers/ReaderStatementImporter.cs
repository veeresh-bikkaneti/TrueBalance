using Application.Papers.Headers;
using Application.Interfaces;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Enums;

namespace Infrastructure.Papers.Readers;

/// <summary>
/// Keeps the existing <see cref="IStatementImporter"/> consumers (the watched folder,
/// the old upload route, the import use cases) working now that the format readers
/// sit behind <see cref="IPaperReader"/>: one adapter per format, turning the neutral
/// model's first table into parsed rows with the confirmed column map and sign layout.
/// </summary>
public sealed class ReaderStatementImporter : IStatementImporter
{
    private readonly IPaperReader _reader;
    private readonly string _extension;

    public ReaderStatementImporter(IPaperReader reader, string extension)
    {
        _reader = reader;
        _extension = extension;
    }

    public bool SupportsExtension(string extension)
        => string.Equals(extension, _extension, StringComparison.OrdinalIgnoreCase);

    public async Task<ParsedStatement> ParseAsync(Stream content, CsvColumnMap? map, CancellationToken cancellationToken = default)
    {
        PaperDocument document;
        try
        {
            document = await _reader.ReadAsync(content, _extension, cancellationToken);
        }
        catch (PaperReadException ex)
        {
            throw new StatementParseException(ex.Message);
        }

        var tables = document.Tables;
        if (tables.Count == 0) throw new StatementParseException("No statement rows were found.");
        // TD-183: a Word or HTML file reads its first table unless the person picked another one.
        // A PDF keeps its largest table, as before.
        var tableIndex = map?.TableIndex ?? (_reader is PdfPaperReader
            ? Enumerable.Range(0, tables.Count).OrderByDescending(i => tables[i].Rows.Count).First()
            : 0);
        if (tableIndex < 0 || tableIndex >= tables.Count) throw new StatementParseException("That table is not in this file.");
        var table = tables[tableIndex];
        // Dated rows on a page that made no table, or in any table but the one kept, would vanish, so the import stops.
        if (_reader is PdfPaperReader && HeaderRows.UnreadWarnings(document.Tables, PaperValues.Checks)
                .Concat(document.Warnings.Where(w => w.Contains("was not read as a table"))).FirstOrDefault() is { } unread)
            throw new StatementParseException(unread);
        var headers = table.Headers;

        int IndexOf(string? name, string column, bool optional, params string[] words)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                for (var i = 0; i < headers.Count; i++)
                    if (string.Equals(headers[i].Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))
                        return i;
                // Balance and indicator are optional: their header may simply not be there.
                if (optional) return -1;
                throw new StatementParseException(1, column);
            }
            for (var i = 0; i < headers.Count; i++)
                if (words.Any(w => headers[i].Trim().ToLowerInvariant().Contains(w)))
                    return i;
            return -1;
        }

        var dateCol = IndexOf(map?.Date, "date", false, "date", "posted");
        var descCol = IndexOf(map?.Description, "description", false, "description", "payee", "details", "memo");
        var amountCol = IndexOf(map?.Amount, "amount", false, "amount");
        var debitCol = IndexOf(map?.Debit, "debit", false, "debit", "withdrawal", "money out");
        var creditCol = IndexOf(map?.Credit, "credit", false, "credit", "deposit", "money in");
        var balanceCol = IndexOf(map?.Balance, "balance", true, "balance");
        var indicatorCol = IndexOf(map?.IndicatorColumn, "indicator", true, "indicator", "dr", "cr", "type");

        // Without saved names, the plain headers are expected: amount, or debit and credit.
        // A map with blank names (the confirmed layout, no profile) guesses them the same way.
        if (map is null || string.IsNullOrWhiteSpace(map.Date))
        {
            if (amountCol < 0 && debitCol >= 0 && creditCol >= 0)
                amountCol = -1;
            else if (amountCol < 0)
            {
                // Headerless papers fall back to the positional layout.
                dateCol = 0;
                descCol = 1;
                amountCol = 2;
                balanceCol = -1;
            }
        }

        var layout = map?.AmountLayout
            ?? (amountCol >= 0 ? AmountLayout.Signed : AmountLayout.DebitCredit);

        // A DR/CR column beats a "signed amount" reading: unsigned DR rows would post as money in.
        var marker = PaperValues.MarkerColumn(table);
        var useMarker = marker >= 0 && amountCol >= 0 && layout is AmountLayout.Signed or AmountLayout.SignedReversed;
        if (useMarker)
        {
            layout = AmountLayout.Indicator;
            indicatorCol = marker;
            if (map is not null)
                map = map with
                {
                    AmountLayout = layout, IndicatorColumn = headers[marker], MoneyInMarker = "CR", MoneyOutMarker = "DR"
                };
        }

        // Only a starting guess for the preview: an import always names its layout.
        // If any debit in the file is positive, a negative one is a reversal. If none
        // is, the bank signs its debits and they are all money out.
        var positiveDebits = debitCol >= 0 && table.Rows.Any(r => debitCol < r.Count
            && r[debitCol].Text.Trim() is { } cell && !cell.StartsWith('-') && !cell.StartsWith('(')
            && cell.Any(c => c is >= '1' and <= '9'));
        var debitsCarryMinus = map?.AmountLayout is null ? layout == AmountLayout.DebitCredit && !positiveDebits
            : map.DebitsCarryMinus;

        var rows = new List<ParsedRow>();
        for (var i = 0; i < table.Rows.Count; i++)
        {
            var row = table.Rows[i];
            var rowNumber = row.Count > 0 ? row[0].Row : i + 1;
            string? Cell(int col) => col >= 0 && col < row.Count ? row[col].Text : null;
            string CellOrZero(int col) => string.IsNullOrWhiteSpace(Cell(col)) ? "0" : Cell(col)!;

            if (string.IsNullOrWhiteSpace(Cell(dateCol)) && string.IsNullOrWhiteSpace(Cell(amountCol))
                && string.IsNullOrWhiteSpace(Cell(debitCol)) && string.IsNullOrWhiteSpace(Cell(creditCol)))
                continue;

            DateOnly date;
            try
            {
                date = PaperValues.Date(Cell(dateCol) ?? string.Empty, map?.DateFormat, rowNumber);
            }
            catch (PaperReadException)
            {
                throw new StatementParseException(rowNumber, "date");
            }

            decimal amount;
            try
            {
                amount = layout switch
                {
                    AmountLayout.Signed => PaperValues.Amount(CellOrZero(amountCol), rowNumber),
                    AmountLayout.SignedReversed => -PaperValues.Amount(CellOrZero(amountCol), rowNumber),
                    AmountLayout.DebitCredit => PaperValues.Amount(CellOrZero(creditCol), rowNumber)
                        - (debitsCarryMinus ? -1m : 1m) * PaperValues.Amount(CellOrZero(debitCol), rowNumber),
                    AmountLayout.Indicator => IndicatorAmount(CellOrZero(amountCol), Cell(indicatorCol),
                        useMarker ? "CR" : map?.MoneyInMarker, useMarker ? "DR" : map?.MoneyOutMarker, rowNumber),
                    _ => throw new StatementParseException(rowNumber, "amount")
                };
            }
            catch (PaperReadException)
            {
                throw new StatementParseException(rowNumber, "amount");
            }

            decimal? balance = null;
            if (balanceCol >= 0 && !string.IsNullOrWhiteSpace(Cell(balanceCol)))
            {
                try
                {
                    balance = PaperValues.Amount(Cell(balanceCol)!, rowNumber);
                }
                catch (PaperReadException)
                {
                    throw new StatementParseException(rowNumber, "balance");
                }
            }

            rows.Add(new ParsedRow(rowNumber, date, Cell(descCol) ?? string.Empty, amount, balance));
        }

        // The names the import really read, whether the person typed them, a profile held them, or the guess found them.
        string? Name(int col) => col >= 0 && col < headers.Count ? headers[col].Trim() : null;
        var used = new Dictionary<int, string>();
        void Use(int col, string role)
        {
            if (col >= 0 && col < headers.Count) used.TryAdd(col, role);
        }
        Use(dateCol, "date");
        Use(descCol, "description");
        if (layout == AmountLayout.DebitCredit)
        {
            Use(debitCol, "debit");
            Use(creditCol, "credit");
        }
        else Use(amountCol, "amount");
        Use(balanceCol, "balance");
        if (layout == AmountLayout.Indicator) Use(indicatorCol, "indicator");

        var applied = new CsvColumnMap(
            Name(dateCol) ?? string.Empty,
            Name(descCol) ?? string.Empty,
            layout == AmountLayout.DebitCredit ? null : Name(amountCol),
            layout == AmountLayout.DebitCredit ? Name(debitCol) : null,
            layout == AmountLayout.DebitCredit ? Name(creditCol) : null,
            Name(balanceCol),
            map?.DateFormat,
            layout, debitsCarryMinus,
            layout == AmountLayout.Indicator ? Name(indicatorCol) : null,
            useMarker ? "CR" : map?.MoneyInMarker,
            useMarker ? "DR" : map?.MoneyOutMarker,
            tableIndex);
        var columns = used.OrderBy(pair => pair.Key).Select(pair => new ReadColumn(headers[pair.Key].Trim(), pair.Value)).ToList();
        var notImported = headers.Select((header, index) => (Header: header.Trim(), Index: index))
            .Where(item => item.Header.Length > 0 && !used.ContainsKey(item.Index))
            .Select(item => item.Header).ToList();
        return new ParsedStatement(rows, IsExperimental: _reader is PdfPaperReader)
        {
            AppliedMap = applied,
            Columns = columns,
            NotImported = notImported,
            TableCount = tables.Count,
            TableIndex = tableIndex
        };
    }

    private static decimal IndicatorAmount(string raw, string? indicator, string? moneyIn, string? moneyOut, int row)
    {
        var amount = Math.Abs(PaperValues.Amount(raw, row));
        var cell = (indicator ?? string.Empty).Trim();
        if (moneyOut is not null && cell.Equals(moneyOut.Trim(), StringComparison.OrdinalIgnoreCase)) return -amount;
        if (moneyIn is not null && cell.Equals(moneyIn.Trim(), StringComparison.OrdinalIgnoreCase)) return amount;
        throw new StatementParseException(row, "indicator");
    }

    /// <summary>One text line of a PDF paper (words already grouped): date, description words, amount, balance.</summary>
    public static ParsedStatement ParsePdfText(string text)
    {
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 3 || !PaperValues.IsDate(tokens[0]) || !PaperValues.IsAmount(tokens[^1]) || !PaperValues.IsAmount(tokens[^2]))
            throw new StatementParseException("The line could not be read.");
        var date = PaperValues.Date(tokens[0], null, 1);
        var amount = PaperValues.Amount(tokens[^2], 1);
        var balance = PaperValues.Amount(tokens[^1], 1);
        var description = string.Join(' ', tokens[1..^2]);
        return new ParsedStatement(new[] { new ParsedRow(1, date, description, amount, balance) }, IsExperimental: true);
    }
}
