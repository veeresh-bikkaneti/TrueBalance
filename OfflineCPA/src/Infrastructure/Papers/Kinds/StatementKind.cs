using Application.Interfaces;
using System.Globalization;
using System.Text.RegularExpressions;
using Application.Papers;
using Application.Papers.Headers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds;

/// <summary>
/// The statement kind: a bank or card statement. Rule-based detector, template-mapped
/// records, and the balance, completeness and duplicate checks. Rules, never AI.
/// </summary>
public sealed class StatementKind(IPiiMasker? masker = null) : IPaperKind
{
    public const string KindId = "statement";

    private const int MaxNotReadText = 200;

    /// <summary>
    /// BG-186: the sentence Add gives when no bank account is picked. The destination throws it and
    /// the check screen returns it, so the two can never drift apart.
    /// </summary>
    public const string NoBankAccountSentence = "Pick the bank account these lines belong to.";

    public string Id => KindId;
    public string DisplayName => "Bank or card statement";
    public string DestinationLabel => "Goes to: Sort and post";
    public bool Enabled => true;

    public IReadOnlyList<PaperField> Fields { get; } = new[]
    {
        new PaperField("date", true, "The day the line posted.", PaperFieldType.Date),
        new PaperField("description", true, "What the line was for, the payee.", PaperFieldType.Text),
        new PaperField("amount", true, "The signed amount, money in positive.", PaperFieldType.Amount),
        new PaperField("balance", false, "The running balance after the line.", PaperFieldType.Balance),
        new PaperField("debit", false, "Money out, when the paper splits amounts.", PaperFieldType.Amount),
        new PaperField("credit", false, "Money in, when the paper splits amounts.", PaperFieldType.Amount)
    };

    public KindSuggestion Score(PaperDocument document)
    {
        var evidence = new List<string>();
        var score = 0;
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        if (table is null || table.Rows.Count == 0)
            return new KindSuggestion(0, new[] { "No table was found on this paper." });

        var headers = table.Headers.ToList();
        // BG-217: the same vocabulary the guesser and the header detector read, so a plural header
        // ("Withdrawals", "Deposits") scores this kind as a statement instead of falling through.
        var hasDate = headers.Any(h => HeaderVocabulary.MatchesField(h, "date"));
        var hasAmount = headers.Any(h => HeaderVocabulary.MatchesField(h, "amount"))
                        || (headers.Any(h => HeaderVocabulary.MatchesField(h, "debit"))
                            && headers.Any(h => HeaderVocabulary.MatchesField(h, "credit")));
        var hasBalance = headers.Any(h => HeaderVocabulary.MatchesField(h, "balance"));
        var hasDescription = headers.Any(h => HeaderVocabulary.MatchesField(h, "description"));
        var headerWords = document.Lines.Any(l => HeaderVocabulary.MatchesKindLine(l.Text, KindId));

        if (hasDate) { score += 30; evidence.Add("A date column in the table."); }
        if (hasAmount) { score += 25; evidence.Add("An amount column in the table."); }
        if (hasBalance) { score += 15; evidence.Add("A running balance column."); }
        if (hasDescription) { score += 10; evidence.Add("A description or payee column."); }
        if (headerWords) { score += 15; evidence.Add("Header lines mention a statement period or balances."); }
        if (table.Rows.Count >= 2) { score += 5; evidence.Add("Several rows in one table."); }

        return new KindSuggestion(Math.Min(100, score), evidence);
    }

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template)
        => MapRows(document, template).Records;

    /// <summary>BG-215: the rows this kind read but could not turn into records, listed not dropped.</summary>
    public IReadOnlyList<NotReadLine> NotRead(PaperDocument document, PaperTemplate template)
        => MapRows(document, template).NotRead;

    /// <summary>
    /// BG-218: a statement needs an amount column, or the debit and credit columns. Without this the
    /// person who maps a debit/credit statement is told to "map the amount column first" on a paper
    /// that has no amount column at all, and the layout can never be saved.
    /// </summary>
    public IReadOnlyList<string> MissingNeeded(IReadOnlyDictionary<string, FieldMapEntry?> map, IReadOnlyList<string> headers)
    {
        int? ColumnOf(string field)
            => map.TryGetValue(field, out var entry) ? entry?.ResolveColumn(headers) : null;

        var missing = new List<string>();
        foreach (var field in Fields.Where(f => f.Needed))
        {
            if (field.Name == "amount")
            {
                if (ColumnOf("amount") is not null) continue;
                if (ColumnOf("debit") is not null || ColumnOf("credit") is not null) continue;
                missing.Add(field.Name);
                continue;
            }

            if (ColumnOf(field.Name) is null) missing.Add(field.Name);
        }

        return missing;
    }

    /// <summary>
    /// BG-215: one place decides which rows become records. A row with no readable date is left out
    /// and reported (a trailing totals row is the common case); a row with neither a date nor an
    /// amount was never a statement line. If more than half the rows have no readable date the paper
    /// is still refused with the sentence it gave before, because that is a wrong column, not a tail.
    /// </summary>
    private (List<KindRecord> Records, List<NotReadLine> NotRead) MapRows(PaperDocument document, PaperTemplate template)
    {
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()
            ?? throw new PaperReadException("No table was found on this paper.");
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        var options = PaperOptions.Parse(template.OptionsJson);
        var columns = new Dictionary<string, int?>();
        foreach (var field in Fields)
        {
            map.TryGetValue(field.Name, out var entry);
            columns[field.Name] = entry?.ResolveColumn(table.Headers);
        }

        var records = new List<KindRecord>();
        var marker = Readers.PaperValues.MarkerColumn(table);
        // BG-239: the lines skipped above the header are listed too.
        var notRead = new List<NotReadLine>();
        for (var i = 0; i < table.SkippedAbove.Count; i++)
        {
            var above = table.SkippedAbove[i];
            // BG-286: a line the person typed in is a row now; the rest can still be added by hand.
            if (document.HandRows.FirstOrDefault(r => r.IsFor(above)) is { } typed) records.Add(ByHand(typed, options));
            else notRead.Add(new NotReadLine(above[0].Row, RowText(above), "Above the column header.", i));
        }
        notRead.AddRange(table.BalanceLines
            .Select(row => new NotReadLine(row[0].Row, RowText(row), "Balance line")));
        var undated = 0;
        var unpriced = 0;
        foreach (var row in table.Rows)
        {
            string? Cell(int? column) => column is { } c && c < row.Count ? row[c].Text : null;
            var values = new Dictionary<string, string>
            {
                ["date"] = Cell(columns["date"]) ?? string.Empty,
                ["description"] = Cell(columns["description"]) ?? string.Empty,
                ["amount"] = Cell(columns["amount"]) ?? string.Empty,
                ["balance"] = Cell(columns["balance"]) ?? string.Empty,
                ["debit"] = Cell(columns["debit"]) ?? string.Empty,
                ["credit"] = Cell(columns["credit"]) ?? string.Empty
            };
            var hasAmount = !string.IsNullOrWhiteSpace(values["amount"])
                            || !string.IsNullOrWhiteSpace(values["debit"])
                            || !string.IsNullOrWhiteSpace(values["credit"]);
            // A row with no date and no amount is not a statement line.
            if (string.IsNullOrWhiteSpace(values["date"]) && !hasAmount)
                continue;

            var line = row.Count > 0 ? row[0].Row : 0;
            var dated = DateTryParse(values["date"], options, out _);
            var priced = AmountTryParse(values["amount"], options, out _)
                         || AmountTryParse(values["debit"], options, out _)
                         || AmountTryParse(values["credit"], options, out _);

            // A total or balance line is not a transaction. The label has to be the whole cell, so a
            // shop called "Total Something" is still counted as a row that was not read.
            if (SummaryLabel.IsMatch(values["date"])
                || (!priced && EndLine.IsMatch(RowText(row).Replace(" | ", " ")))
                || (SummaryLabel.IsMatch(values["description"]) && (!dated || !hasAmount)))
            {
                notRead.Add(new NotReadLine(line, RowText(row), "A total or balance line, not a transaction."));
                continue;
            }

            if (!dated)
            {
                undated++;
                notRead.Add(new NotReadLine(line, RowText(row), NoDate));
                continue;
            }

            // Listed here rather than passed on: a row with no amount used to fail the whole review.
            if (!priced)
            {
                unpriced++;
                notRead.Add(new NotReadLine(line, RowText(row), NoAmount));
                continue;
            }

            // A DR/CR column decides the sign, whatever sign the amount was printed with.
            var way = Cell(marker < 0 ? null : marker)?.Trim().ToUpperInvariant();
            if (way is "DR" or "CR" && AmountTryParse(values["amount"], options, out var signedAmount))
            {
                // Parse() flips a SignedReversed amount again, so write it pre-flipped.
                var negative = (way == "DR") != (options.Layout == AmountLayout.SignedReversed);
                values["amount"] = (negative ? "-" : string.Empty)
                    + Math.Abs(signedAmount).ToString(CultureInfo.InvariantCulture);
            }

            records.Add(new KindRecord(values));
        }

        if (undated > 0 && undated * 2 > table.Rows.Count)
            throw new PaperReadException("A row has no readable date.");
        if (records.Count == 0 && unpriced > 0)
            throw new PaperReadException("A row has no readable amount.");

        return (records, notRead);
    }

    /// <summary>Written the way <see cref="Parse"/> reads it back, whatever the paper's own layout is.</summary>
    private static KindRecord ByHand(HandRow row, PaperOptions options)
    {
        var amount = options.Layout == AmountLayout.SignedReversed ? -row.Amount : row.Amount;
        return new KindRecord(new Dictionary<string, string>
        {
            ["date"] = row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["description"] = row.Description,
            ["amount"] = amount.ToString(CultureInfo.InvariantCulture),
            ["balance"] = string.Empty,
            ["debit"] = string.Empty,
            ["credit"] = string.Empty
        });
    }

    public const string SwappedSentence =
        "The signs look swapped for this account: the balances only add up with money in and money out turned around. "
        + "Change how amounts are read on the map step, or pick the account this paper belongs to.";

    private const string NoDate = "No readable date on this line.";
    private const string NoAmount = "No readable amount on this line.";

    private static readonly Regex EndLine = new(@"^\s*(\*+\s*)?end of (the )?statement\b", RegexOptions.IgnoreCase);

    private static readonly Regex SummaryLabel = new(
        @"^\s*(sub-?total|totals?|total (debits|credits|charges|payments|deposits|withdrawals|fees)|(opening|closing|beginning|ending|previous|new|statement) balance|balance (brought|carried) forward)\s*:?\s*$",
        RegexOptions.IgnoreCase);

    /// <summary>The masked cell text of one row, so a person can recognise the line that was not read.</summary>
    private static string RowText(IReadOnlyList<PaperCell> row)
    {
        var text = string.Join(" | ", row.Select(cell => cell.Text.Trim()).Where(text => text.Length > 0));
        return text.Length > MaxNotReadText ? text[..MaxNotReadText] : text;
    }

    /// <summary>
    /// BG-186: the statement's Add check the check screen cannot fix, because the screen has no
    /// bank-account field of its own to type into. A row with no readable date or amount already
    /// refuses at Check, with the same sentence Add raises, so it is not repeated here.
    /// </summary>
    public string? AddRefusal(PaperRecord paper, IReadOnlyList<KindRecord> records, Guid? bankAccountId,
        IReadOnlyCollection<int>? skipRows) =>
        bankAccountId is null || bankAccountId == Guid.Empty ? NoBankAccountSentence : null;

    public IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null,
        AccountType? account = null)
    {
        var options = PaperOptions.Parse(template.OptionsJson);
        var rows = records.Select(r => Parse(r, options)).ToList();

        var checks = new List<PaperCheck>();

        // Balance adds up: opening plus charges minus payments equals closing.
        // The same reader Add and the import route use.
        var reading = SignReader.Read(rows.Select(r => (r.Amount, r.Balance)).ToList(), options.Meaning, account);
        checks.Add(reading switch
        {
            _ when account is null && rows.Any(r => r.Balance is not null) => new PaperCheck("Balance adds up", PaperCheckStatus.NotChecked,
                "Pick the account this paper belongs to, and we check the balances against it."),
            { Check: BalanceCheck.Passed } => new PaperCheck("Balance adds up", PaperCheckStatus.Passed,
                "The running balance matches the amounts."),
            { Check: BalanceCheck.Failed, SignsSwapped: true } => new PaperCheck("Balance adds up", PaperCheckStatus.Warning,
                SwappedSentence) { BlocksAdd = true },
            { Check: BalanceCheck.Failed } => new PaperCheck("Balance adds up", PaperCheckStatus.Warning,
                "The running balance does not match these amounts. Review each row before adding."),
            { PrintedProven: true } => new PaperCheck("Balance adds up", PaperCheckStatus.NotChecked,
                $"{KindParsing.Count(reading.Unproven, "line")} at the top {(reading.Unproven == 1 ? "has no balance, so it was" : "have no balance, so they were")} not checked. The lines below add up."),
            _ => new PaperCheck("Balance adds up", PaperCheckStatus.NotChecked,
                "No running balance on this paper, so this was not checked.")
        });

        // Every line read: rows with a date and an amount against rows turned into records.
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var lineCount = 0;
        if (table is not null)
        {
            var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
            var dateCol = map.TryGetValue("date", out var de) ? de?.ResolveColumn(table.Headers) : null;
            var amountCol = map.TryGetValue("amount", out var ae) ? ae?.ResolveColumn(table.Headers) : null;
            var debitCol = map.TryGetValue("debit", out var dbe) ? dbe?.ResolveColumn(table.Headers) : null;
            var creditCol = map.TryGetValue("credit", out var cre) ? cre?.ResolveColumn(table.Headers) : null;
            foreach (var row in table.Rows)
            {
                string? Cell(int? c) => c is { } i && i < row.Count ? row[i].Text : null;
                var hasDate = DateTryParse(Cell(dateCol), options, out _);
                var hasAmount = AmountTryParse(Cell(amountCol) ?? Cell(debitCol) ?? Cell(creditCol), options, out _);
                if (hasDate && hasAmount) lineCount++;
            }
        }
        // BG-286: a skipped line typed in by hand is a line with a date and an amount too.
        lineCount += document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()?
            .SkippedAbove.Count(line => document.HandRows.Any(r => r.IsFor(line))) ?? 0;
        // A row the reader skipped is missing from both counts, so matching counts alone prove nothing.
        // Preamble and total lines are listed for the reader, but they are not transactions we missed.
        var skipped = NotRead(document, template).Count(n => n.Reason is NoDate or NoAmount);
        checks.Add(skipped > 0
            ? new PaperCheck("Every line read", PaperCheckStatus.Warning, $"{skipped} line(s) were not read. See the lines not read below.")
            : lineCount == 0 && records.Count == 0
            ? new PaperCheck("Every line read", PaperCheckStatus.NotChecked, "No rows were read, so this was not checked.")
            : lineCount == records.Count
            ? new PaperCheck("Every line read", PaperCheckStatus.Passed, $"{KindParsing.Count(records.Count, "line")} became {(records.Count == 1 ? "a record" : "records")}.")
            : new PaperCheck("Every line read", PaperCheckStatus.Warning,
                $"{lineCount} lines have a date and an amount, but {records.Count} became records. Nothing was dropped silently."));

        // Already in your books: the existing duplicate match.
        var existing = existingRows.ToLookup(r => (r.Date, r.Amount));
        var duplicates = rows.Count(r => existing[(r.Date, r.Amount)].Any(e => Application.Expenses.ExpenseMatcher.SameLine(r.Description, e, masker)));
        checks.Add(rows.Count == 0 || existingRows.Count == 0
            ? new PaperCheck("Already in your books", PaperCheckStatus.NotChecked, "Nothing to compare with yet, so this was not checked.")
            : duplicates == 0
            ? new PaperCheck("Already in your books", PaperCheckStatus.Passed, "No line matches one already staged.")
            : new PaperCheck("Already in your books", PaperCheckStatus.Warning,
                $"{duplicates} of {rows.Count} lines match rows already in your books. They are flagged, not dropped."));

        return checks;
    }

    public static string MatchKeyOf(string text)
        => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>Parses one record into typed values with the template's options. Invariant culture, decimal money.</summary>
    public static (DateOnly Date, string Description, decimal Amount, decimal? Balance) Parse(KindRecord record, PaperOptions options)
    {
        var values = record.Values;
        if (!DateTryParse(values.GetValueOrDefault("date"), options, out var date))
            throw new PaperReadException("A row has no readable date.");
        var description = values.GetValueOrDefault("description") ?? string.Empty;
        if (!AmountTryParse(values.GetValueOrDefault("amount"), options, out var amount))
        {
            var debit = AmountTryParse(values.GetValueOrDefault("debit"), options, out var d) ? d : 0m;
            var credit = AmountTryParse(values.GetValueOrDefault("credit"), options, out var c) ? c : 0m;
            if (!AmountTryParse(values.GetValueOrDefault("debit"), options, out _) && !AmountTryParse(values.GetValueOrDefault("credit"), options, out _))
                throw new PaperReadException("A row has no readable amount.");
            amount = options.Layout == AmountLayout.DebitCredit
                ? credit + (options.DebitsCarryMinus ? debit : -debit)
                : credit - debit;
        }
        var balance = BalanceTryParse(values.GetValueOrDefault("balance"), out var b) ? b : (decimal?)null;
        return (date, description, amount, balance);
    }

    public static bool DateTryParse(string? text, PaperOptions options, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var styles = DateTimeStyles.AllowWhiteSpaces;
        if (DateOnly.TryParseExact(text.Trim(), options.DateStyle, CultureInfo.InvariantCulture, styles, out date))
            return true;
        return DateOnly.TryParse(text.Trim(), CultureInfo.InvariantCulture, styles, out date);
    }

    public static bool AmountTryParse(string? text, PaperOptions options, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        var negative = t.StartsWith('(') && t.EndsWith(')');
        if (negative) t = t[1..^1];
        if (!decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out amount)) return false;
        amount = options.Layout == AmountLayout.SignedReversed ? -amount : amount;
        if (negative) amount = -amount;
        return true;
    }

    public static bool BalanceTryParse(string? text, out decimal balance)
    {
        balance = 0m;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        var negative = t.StartsWith('(') && t.EndsWith(')');
        if (negative) t = t[1..^1];
        if (!decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out balance)) return false;
        if (negative) balance = -balance;
        return true;
    }
}
