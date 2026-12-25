using System.Text.RegularExpressions;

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
    private static readonly Regex BalanceWords = new(
        @"^[^A-Za-z]*(?:(?:your|account|statement)\s+)?(opening|beginning|previous|closing|ending)\s+balance\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// A line that states a balance is never a transaction, wherever it sits. Its words must start with the
    /// balance, after any date or figure, so "Payment on previous balance" stays a payment. It needs a
    /// figure, so a header that merely names an "Ending balance" column stays a header.
    /// </summary>
    public static bool IsBalanceLine(string text) => BalanceWords.IsMatch(text) && text.Any(char.IsAsciiDigit);

    /// <summary>
    /// Joins a table that carries on, on a later page, into the one it continues: the same printed header,
    /// or no rows at all, or (for pages) no header and the same number of columns.
    /// </summary>
    public static List<PaperTable> JoinTables(IEnumerable<PaperTable> tables, bool joinUnlabelled = false)
    {
        var joined = new List<PaperTable>();
        foreach (var next in tables)
        {
            var at = joined.FindIndex(first =>
                next.Rows.Count == 0
                || (next.HeadersDetected && first.Headers.SequenceEqual(next.Headers, StringComparer.OrdinalIgnoreCase))
                || (joinUnlabelled && !next.HeadersDetected && first.Headers.Count == next.Headers.Count));
            if (at < 0)
            {
                joined.Add(next);
                continue;
            }

            joined[at] = joined[at] with
            {
                Rows = joined[at].Rows.Concat(next.Rows).ToList(),
                SkippedAbove = joined[at].SkippedAbove.Concat(next.SkippedAbove).ToList(),
                BalanceLines = joined[at].BalanceLines.Concat(next.BalanceLines).ToList(),
            };
        }

        return joined;
    }

    /// <summary>A paper's kind reads one table, so money left in any other one is said out loud.</summary>
    public static IEnumerable<string> UnreadWarnings(IReadOnlyList<PaperTable> tables, ValueChecks checks)
        => tables.OrderByDescending(t => t.Rows.Count).Skip(1)
            .Where(t => t.Rows.Any(row => HoldsMoneyLine(row, checks)))
            .Select(t => "Another table with dated amounts was not read. Check it against your paper.")
            .Take(1);

    /// <summary>
    /// Lists the lines outside the tables: balance lines wherever they sit, and every other line among the
    /// first <paramref name="above"/>, which come before the first table. They go on the largest table,
    /// which is the one the paper's kind reads. A clear money line above that table stays a row in it.
    /// </summary>
    public static List<PaperTable> WithOutsideLines(List<PaperTable> tables, IReadOnlyList<PaperLine> outside, int above,
        ValueChecks checks)
    {
        if (tables.Count == 0) return tables;

        var money = MoneyRows(tables, outside.Take(above).ToList(), checks);

        static IReadOnlyList<PaperCell> Cell(PaperLine line) => new[] { new PaperCell(line.Text, line.Page, line.Line, 0) };
        var balances = outside.Where(line => IsBalanceLine(line.Text)).Select(Cell).ToList();
        var skipped = outside.Take(above).Where(line => !IsBalanceLine(line.Text) && !money.ContainsKey(line))
            .Select(Cell).ToList();
        var largest = tables.OrderByDescending(t => t.Rows.Count).First();
        tables[tables.IndexOf(largest)] = largest with
        {
            Rows = money.Values.Concat(largest.Rows).ToList(),
            SkippedAbove = skipped.Concat(largest.SkippedAbove).ToList(),
            BalanceLines = balances.Concat(largest.BalanceLines).ToList(),
        };
        return tables;
    }

    private static readonly Regex DatedLine = new(@"^(\S+)\s+(\S.*?)\s+(\S+)$", RegexOptions.Compiled);
    private static readonly Regex Cents = new(@"\.\d{2}\)?$", RegexOptions.Compiled);
    private static readonly Regex DateShape = new(@"\d{1,4}[/-]\d{1,2}[/-]\d{1,4}", RegexOptions.Compiled);
    private static readonly Regex NoticeWords = new(
        @"\b(balance|totals?|due|minimum|limit|summary|period|as of)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private const int MaxDescriptionWords = 10;

    /// <summary>
    /// The paragraphs above a table that can only be a transaction, as rows of that table. It never
    /// guesses: one table with exactly a date, a description and an amount column, a line that starts
    /// with a date and ends with one amount with cents, and nothing in between that reads as another
    /// date, another sum or a notice. A line the paper says twice, or that the table already holds, is
    /// left alone. The description stays one cell, so masking sees all of it.
    /// </summary>
    private static Dictionary<PaperLine, IReadOnlyList<PaperCell>> MoneyRows(
        IReadOnlyList<PaperTable> tables, IReadOnlyList<PaperLine> above, ValueChecks checks)
    {
        var rows = new Dictionary<PaperLine, IReadOnlyList<PaperCell>>();
        if (tables is not [{ HeadersDetected: true, Headers.Count: 3 } table]) return rows;
        if (table.Headers.Any(h => HeaderVocabulary.MatchesField(h, "debit")
                || HeaderVocabulary.MatchesField(h, "credit") || HeaderVocabulary.MatchesField(h, "balance"))) return rows;

        int Column(string field)
        {
            var found = Enumerable.Range(0, 3)
                .Where(i => HeaderVocabulary.MatchesField(table.Headers[i], field)).ToList();
            return found.Count == 1 ? found[0] : -1;
        }

        int date = Column("date"), description = Column("description"), amount = Column("amount");
        if (date < 0 || description < 0 || amount < 0 || new[] { date, description, amount }.Distinct().Count() != 3)
            return rows;

        foreach (var line in above)
        {
            var match = DatedLine.Match(line.Text);
            if (!match.Success || above.Count(other => other.Text == line.Text) > 1) continue;

            var (day, what, sum) = (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
            if (!checks.IsDate(day) || !checks.IsAmount(sum) || !Cents.IsMatch(sum) || !IsPlainDescription(what, checks))
                continue;
            if (table.Rows.Any(row => row.Count > Math.Max(date, amount)
                    && row[date].Text == day && Digits(row[amount].Text) == Digits(sum))) continue;

            var cells = new string[3];
            (cells[date], cells[description], cells[amount]) = (day, what, sum);
            rows.Add(line, cells.Select((text, i) => new PaperCell(text, line.Page, line.Line, i)).ToList());
        }

        return rows;

        static string Digits(string sum) => sum.Replace("$", string.Empty).Replace(",", string.Empty);
    }

    private static bool IsPlainDescription(string text, ValueChecks checks)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= MaxDescriptionWords
               && text.Any(char.IsLetter)
               && !NoticeWords.IsMatch(text)
               && !DateShape.IsMatch(text)
               && !words.Any(word => checks.IsDate(word) || (checks.IsAmount(word) && Cents.IsMatch(word)))
               // A sign, a currency mark or a label left hanging before the amount changes what it means.
               && words[^1] is not ("-" or "+" or "$" or "(") && !text.EndsWith(':');
    }

    /// <summary>
    /// Turns a grid of cells into a table. <paramref name="loose"/> are lines outside the grid: those above
    /// the header (or above the grid, when none is found) are listed as skipped.
    /// </summary>
    public static PaperTable ToTable(IReadOnlyList<IReadOnlyList<PaperCell>> rows, int page, ValueChecks checks,
        IReadOnlyList<PaperCell>? loose = null, bool headerMayStandAlone = false)
    {
        var balances = rows.Where(row => IsBalanceLine(RowText(row))).Select(Whole)
            .Concat((loose ?? Array.Empty<PaperCell>()).Where(cell => IsBalanceLine(cell.Text))
                .Select(cell => (IReadOnlyList<PaperCell>)new[] { cell }))
            .OrderBy(row => row[0].Row).ToList();
        rows = rows.Where(row => !IsBalanceLine(RowText(row))).ToList();
        loose = loose?.Where(cell => !IsBalanceLine(cell.Text)).ToList();

        // A lone row is data, unless the format says a header with nothing under it is still a header.
        var detection = rows.Count < 2 && !headerMayStandAlone ? HeaderDetection.None : Detect(rows, checks);
        var top = detection.Found ? rows[detection.SourceRow] : rows.FirstOrDefault();
        var table = detection.Found
            ? Cut(rows, detection.SourceRow, detection.Labels, page, checks)
            : Unlabelled(rows, page);
        table = table with { BalanceLines = balances };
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
            .Select(Whole)
            .ToList();

        return new PaperTable(labels, kept.Concat(rows.Skip(headerRow + 1)).ToList(), page) { SkippedAbove = skipped };
    }

    private static string RowText(IReadOnlyList<PaperCell> row)
        => string.Join(' ', row.Where(c => !string.IsNullOrWhiteSpace(c.Text)).Select(c => c.Text.Trim()));

    /// <summary>The line as one cell, so masking sees all of it.</summary>
    private static IReadOnlyList<PaperCell> Whole(IReadOnlyList<PaperCell> row)
        => new[] { row[0] with { Text = RowText(row), Column = 0 } };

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
