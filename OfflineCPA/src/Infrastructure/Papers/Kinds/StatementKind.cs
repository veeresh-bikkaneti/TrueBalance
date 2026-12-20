using System.Globalization;
using Application.Papers;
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
public sealed class StatementKind : IPaperKind
{
    public const string KindId = "statement";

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

    private static readonly string[] DateWords = { "date", "posted", "post date", "transaction date" };
    private static readonly string[] AmountWords = { "amount", "amt" };
    private static readonly string[] DebitWords = { "debit", "withdrawal", "money out", "charges" };
    private static readonly string[] CreditWords = { "credit", "deposit", "money in", "payments" };
    private static readonly string[] BalanceWords = { "balance", "running balance" };
    private static readonly string[] DescriptionWords = { "description", "payee", "details", "memo", "narrative" };
    private static readonly string[] StatementWords = { "statement period", "opening balance", "closing balance", "account summary" };

    public KindSuggestion Score(PaperDocument document)
    {
        var evidence = new List<string>();
        var score = 0;
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        if (table is null || table.Rows.Count == 0)
            return new KindSuggestion(0, new[] { "No table was found on this paper." });

        var headers = table.Headers.Select(h => h.Trim().ToLowerInvariant()).ToList();
        var hasDate = headers.Any(h => DateWords.Any(w => h.Contains(w)));
        var hasAmount = headers.Any(h => AmountWords.Any(w => h.Contains(w)))
                        || headers.Any(h => DebitWords.Any(w => h.Contains(w)) && CreditWords.Any(w => h.Contains(w)));
        var hasBalance = headers.Any(h => BalanceWords.Any(w => h.Contains(w)));
        var hasDescription = headers.Any(h => DescriptionWords.Any(w => h.Contains(w)));
        var headerWords = document.Lines.Any(l => StatementWords.Any(w =>
            l.Text.ToLowerInvariant().Contains(w)));

        if (hasDate) { score += 30; evidence.Add("A date column in the table."); }
        if (hasAmount) { score += 25; evidence.Add("An amount column in the table."); }
        if (hasBalance) { score += 15; evidence.Add("A running balance column."); }
        if (hasDescription) { score += 10; evidence.Add("A description or payee column."); }
        if (headerWords) { score += 15; evidence.Add("Header lines mention a statement period or balances."); }
        if (table.Rows.Count >= 2) { score += 5; evidence.Add("Several rows in one table."); }

        return new KindSuggestion(Math.Min(100, score), evidence);
    }

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template)
    {
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()
            ?? throw new PaperReadException("No table was found on this paper.");
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        var columns = new Dictionary<string, int?>();
        foreach (var field in Fields)
        {
            map.TryGetValue(field.Name, out var entry);
            columns[field.Name] = entry?.ResolveColumn(table.Headers);
        }

        var records = new List<KindRecord>();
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
            // A row with no date and no amount is not a statement line.
            if (string.IsNullOrWhiteSpace(values["date"]) && string.IsNullOrWhiteSpace(values["amount"])
                && string.IsNullOrWhiteSpace(values["debit"]) && string.IsNullOrWhiteSpace(values["credit"]))
                continue;
            records.Add(new KindRecord(values));
        }
        return records;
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
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null)
    {
        var options = PaperOptions.Parse(template.OptionsJson);
        var rows = records.Select(r => Parse(r, options)).ToList();

        var checks = new List<PaperCheck>();

        // Balance adds up: opening plus charges minus payments equals closing.
        // BG-159: when the template does not fix the meaning (FromAccountType) and the
        // account kind is not yet known at preview time, try both directions. A card
        // balance runs opposite to a bank balance; a consistent card CSV must not warn.
        var signed = rows.Select(r => (r.Amount, r.Balance)).ToList();
        var balance = options.Meaning == BalanceMeaning.FromAccountType
            ? RunningBalance.CheckEitherDirection(signed)
            : RunningBalance.Check(signed, RunningBalance.Resolve(options.Meaning, null));
        checks.Add(balance switch
        {
            BalanceCheck.Passed => new PaperCheck("Balance adds up", PaperCheckStatus.Passed,
                "The running balance matches the amounts."),
            BalanceCheck.Failed => new PaperCheck("Balance adds up", PaperCheckStatus.Warning,
                "The running balance does not match these amounts. Review each row before adding."),
            _ => new PaperCheck("Balance adds up", PaperCheckStatus.Passed,
                "No running balance on this paper, so nothing to add up.")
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
        checks.Add(lineCount == records.Count
            ? new PaperCheck("Every line read", PaperCheckStatus.Passed, $"{records.Count} lines became records.")
            : new PaperCheck("Every line read", PaperCheckStatus.Warning,
                $"{lineCount} lines have a date and an amount, but {records.Count} became records. Nothing was dropped silently."));

        // Already in your books: the existing duplicate match.
        var existing = existingRows.Select(r => (r.Date, r.Amount, r.MatchKey)).ToHashSet();
        var duplicates = rows.Count(r => existing.Contains((r.Date, r.Amount, MatchKeyOf(r.Description))));
        checks.Add(duplicates == 0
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
