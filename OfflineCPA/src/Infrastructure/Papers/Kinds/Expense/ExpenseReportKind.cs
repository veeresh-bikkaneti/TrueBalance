using Application.Interfaces;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;

namespace Infrastructure.Papers.Kinds.Expense;

/// <summary>
/// The expense report kind: a list of expenses (Word, PDF, CSV or a saved web page). Rule-based
/// detector, template-mapped records, and the total, receipt and personal-card checks. The needed
/// fields follow irs.gov "What kind of records should I keep" (payee, amount paid, proof of payment,
/// date incurred, a description) and IRS Publication 583 [Moderate 1/1 each]. The category is never
/// read from the paper; the person picks it from the chart.
/// </summary>
public sealed class ExpenseReportKind(IPiiMasker? masker = null) : IPaperKind
{
    public const string KindId = "expense-report";

    public string Id => KindId;
    public string DisplayName => "Expense report";
    public string DestinationLabel => "Goes to: Expenses";
    public bool Enabled => true;

    public string AddLabel(int count) => $"Add {KindParsing.Count(count, "expense")}";

    public IReadOnlyList<PaperField> Fields { get; } = new[]
    {
        new PaperField("date", true, "The day the expense was paid.", PaperFieldType.Date),
        new PaperField("paidTo", true, "Who was paid.", PaperFieldType.Text),
        new PaperField("amount", true, "How much was paid.", PaperFieldType.Amount),
        new PaperField("purpose", true, "The business purpose.", PaperFieldType.Text),
        new PaperField("paidWith", false, "Paid with: business card, cash or personal card.", PaperFieldType.Text),
        new PaperField("receipt", false, "Whether a receipt is kept, yes or no.", PaperFieldType.Text)
    };

    private static readonly string[] PaidToWords = { "paid to", "payee", "vendor", "paid" };
    private static readonly string[] AmountWords = { "amount", "amt", "total", "cost" };
    private static readonly string[] PurposeWords = { "purpose", "business purpose", "description", "details" };
    private static readonly string[] DateWords = { "date", "paid on", "day" };
    private static readonly string[] ReceiptWords = { "receipt" };
    private static readonly string[] ReportWords = { "expense report", "expenses", "expense summary" };

    public KindSuggestion Score(PaperDocument document)
    {
        var evidence = new List<string>();
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        if (table is null || table.Rows.Count == 0)
            return new KindSuggestion(0, new[] { "No table was found on this paper." });

        var headers = table.Headers.Select(h => h.Trim().ToLowerInvariant()).ToList();
        bool Has(string[] words) => headers.Any(h => words.Any(h.Contains));
        var score = 0;
        if (Has(PaidToWords)) { score += 30; evidence.Add("A \"paid to\" or payee column."); }
        if (Has(AmountWords)) { score += 20; evidence.Add("An amount column."); }
        if (Has(PurposeWords)) { score += 15; evidence.Add("A purpose or description column."); }
        if (Has(DateWords)) { score += 15; evidence.Add("A date column."); }
        if (Has(ReceiptWords)) { score += 10; evidence.Add("A receipt column."); }
        if (document.Lines.Any(l => ReportWords.Any(w => l.Text.ToLowerInvariant().Contains(w))))
        { score += 10; evidence.Add("Header lines mention an expense report."); }
        return new KindSuggestion(Math.Min(100, score), evidence);
    }

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template)
    {
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault()
            ?? throw new PaperReadException("No table was found on this paper.");
        return MapRows(table, template).Records;
    }

    /// <summary>
    /// One place decides which rows become expenses. A total line is not one. A row with a date or
    /// an amount that cannot be read is named and left out, so the good rows can still be added.
    /// </summary>
    private (List<KindRecord> Records, List<string> Bad) MapRows(PaperTable table, PaperTemplate template)
    {
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        var options = PaperOptions.Parse(template.OptionsJson);
        var columns = new Dictionary<string, int?>();
        foreach (var field in Fields)
        {
            map.TryGetValue(field.Name, out var entry);
            columns[field.Name] = entry?.ResolveColumn(table.Headers);
        }

        var records = new List<KindRecord>();
        var bad = new List<string>();
        foreach (var row in table.Rows)
        {
            string? Cell(int? column) => column is { } c && c < row.Count ? row[c].Text : null;
            var values = Fields.ToDictionary(f => f.Name, f => Cell(columns[f.Name]) ?? string.Empty);
            // A row with no date and no amount is not an expense line.
            if (string.IsNullOrWhiteSpace(values["date"]) && string.IsNullOrWhiteSpace(values["amount"]))
                continue;
            if (KindParsing.IsTotalRow(row, values["date"]))
                continue;
            var dated = StatementKind.DateTryParse(values["date"], options, out _);
            if (!dated || !StatementKind.AmountTryParse(values["amount"], options, out _))
            {
                bad.Add($"Line {row[0].Row} has no readable {(dated ? "amount" : "date")}.");
                continue;
            }
            records.Add(new KindRecord(values));
        }
        return (records, bad);
    }

    public IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null,
        AccountType? account = null)
    {
        var options = PaperOptions.Parse(template.OptionsJson);
        var expenses = records.Select(r => Parse(r, options)).ToList();
        var checks = new List<PaperCheck>();

        // Total adds up: the rows against the report's own total line, when it has one.
        decimal? totalLine = null;
        foreach (var line in document.Lines)
        {
            var lower = line.Text.ToLowerInvariant();
            if (!lower.Contains("total")) continue;
            var numbers = System.Text.RegularExpressions.Regex.Matches(lower, @"\(?-?[\d,]+(?:\.\d+)?\)?");
            if (numbers.Count > 0 && KindParsing.NumberTryParse(numbers[^1].Value, out var t)) totalLine = t;
        }
        if (totalLine is null)
        {
            checks.Add(new PaperCheck("Total adds up", PaperCheckStatus.NotChecked, "No total line on this paper, so nothing to add up."));
        }
        else
        {
            var sum = Math.Round(expenses.Sum(e => Math.Abs(e.Amount)), 2);
            checks.Add(Math.Abs(sum - Math.Abs(totalLine.Value)) <= 0.01m
                ? new PaperCheck("Total adds up", PaperCheckStatus.Passed, "The rows add up to the report's total.")
                : new PaperCheck("Total adds up", PaperCheckStatus.Warning,
                    $"The rows add up to {sum:0.00} but the paper's total line says {Math.Abs(totalLine.Value):0.00}. Review each row before adding."));
        }

        // Paid with: a row that does not say how it was paid is a question, not a business-card row.
        var unknownPaidWith = expenses.Count(e => e.PaidWith == PaidWith.NotKnown);
        checks.Add(expenses.Count == 0
            ? new PaperCheck("Paid with", PaperCheckStatus.NotChecked, "No rows were read, so this was not checked.")
            : unknownPaidWith == 0
            ? new PaperCheck("Paid with", PaperCheckStatus.Passed, "Every row says how it was paid.")
            : new PaperCheck("Paid with", PaperCheckStatus.Warning,
                $"{unknownPaidWith} row(s) don't say how they were paid; you'll pick on the Expenses screen."));

        // Rows already in Expenses (same date, amount and paid to, any status) are marked and Add skips them.
        if (existingExpenses is not null)
        {
            var duplicates = DuplicateNotes(template, records, existingExpenses, null)
                .Count(n => n is not null);
            checks.Add(expenses.Count == 0 || existingExpenses.Count == 0
                ? new PaperCheck("Already in Expenses", PaperCheckStatus.NotChecked, "Nothing to compare with yet, so this was not checked.")
                : duplicates == 0
                ? new PaperCheck("Already in Expenses", PaperCheckStatus.Passed, "No row is already in Expenses.")
                : new PaperCheck("Already in Expenses", PaperCheckStatus.Warning,
                    $"{duplicates} row(s) are already in Expenses and Add will skip them."));
        }

        // Receipts: each row that says no warns; nothing is dropped.
        var noReceipt = expenses.Count(e => !e.ReceiptKept && e.ReceiptKnown);
        var unknownReceipt = expenses.Count(e => !e.ReceiptKnown);
        checks.Add(noReceipt == 0
            ? expenses.Count == 0 || unknownReceipt > 0
                ? new PaperCheck("Receipts", PaperCheckStatus.NotChecked,
                    $"{unknownReceipt} row(s) don't say whether a receipt was kept, so this was not fully checked.")
                : new PaperCheck("Receipts", PaperCheckStatus.Passed, "Every row has a receipt.")
            : new PaperCheck("Receipts", PaperCheckStatus.Warning,
                $"{noReceipt} row(s) say no receipt kept. You can add it now and attach one later."));

        // Paid with a personal card: marked for the person to decide how to record it on the Expenses screen.
        var personalCard = expenses.Count(e => e.PaidWith == PaidWith.PersonalCard);
        checks.Add(personalCard == 0
            ? expenses.Count == 0 || unknownPaidWith > 0
                ? new PaperCheck("Paid with a personal card", PaperCheckStatus.NotChecked,
                    $"{unknownPaidWith} row(s) don't say how they were paid, so this was not fully checked.")
                : new PaperCheck("Paid with a personal card", PaperCheckStatus.Passed, "No row was paid with a personal card.")
            : new PaperCheck("Paid with a personal card", PaperCheckStatus.Warning,
                $"{personalCard} row(s) were paid with a personal card. Pick \"Pay me back later\" or \"Count it as money I put in\" for each on the Expenses screen."));

        // Every line read: rows with a date and an amount against rows turned into records.
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var lineCount = 0;
        if (table is not null)
        {
            var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
            var dateCol = map.TryGetValue("date", out var de) ? de?.ResolveColumn(table.Headers) : null;
            var amountCol = map.TryGetValue("amount", out var ae) ? ae?.ResolveColumn(table.Headers) : null;
            foreach (var row in table.Rows)
            {
                string? Cell(int? c) => c is { } i && i < row.Count ? row[i].Text : null;
                if (StatementKind.DateTryParse(Cell(dateCol), options, out _)
                    && StatementKind.AmountTryParse(Cell(amountCol), options, out _))
                    lineCount++;
            }
        }
        var bad = table is null ? new List<string>() : MapRows(table, template).Bad;
        checks.Add(bad.Count > 0
            ? new PaperCheck("Every line read", PaperCheckStatus.Warning,
                $"{string.Join(' ', bad.Take(5))}{(bad.Count > 5 ? $" And {bad.Count - 5} more." : string.Empty)} The other rows can still be added.")
            : lineCount == 0 && records.Count == 0
            ? new PaperCheck("Every line read", PaperCheckStatus.NotChecked, "No rows were read, so this was not checked.")
            : lineCount == records.Count
            ? new PaperCheck("Every line read", PaperCheckStatus.Passed, $"{KindParsing.Count(records.Count, "line")} became {(records.Count == 1 ? "a record" : "records")}.")
            : new PaperCheck("Every line read", PaperCheckStatus.Warning,
                $"{lineCount} lines have a date and an amount, but {records.Count} became records. Nothing was dropped silently."));

        return checks;
    }

    public static ParsedExpense Parse(KindRecord record, PaperOptions options)
    {
        var values = record.Values;
        if (!StatementKind.DateTryParse(values.GetValueOrDefault("date"), options, out var date))
            throw new PaperReadException("A row has no readable date.");
        if (!StatementKind.AmountTryParse(values.GetValueOrDefault("amount"), options, out var amount))
            throw new PaperReadException("A row has no readable amount.");

        var paidWithText = (values.GetValueOrDefault("paidWith") ?? string.Empty).ToLowerInvariant();
        var paidWith = paidWithText.Contains("personal") ? PaidWith.PersonalCard
            : paidWithText.Contains("cash") ? PaidWith.Cash
            : paidWithText.Contains("debit") || paidWithText.Contains("bank") ? PaidWith.DebitOrBank
            : paidWithText.Contains("business") || paidWithText.Contains("card") ? PaidWith.BusinessCard
            : PaidWith.NotKnown; // includes an empty column: not known is a question, never assumed to be the business card
        var receiptKnown = KindParsing.YesNo(values.GetValueOrDefault("receipt"), out var receiptYes);

        return new ParsedExpense(date, values.GetValueOrDefault("paidTo") ?? string.Empty,
            Math.Abs(amount), values.GetValueOrDefault("purpose") ?? string.Empty, paidWith, receiptKnown, receiptYes);
    }

    public sealed record ParsedExpense(
        DateOnly Date, string PaidTo, decimal Amount, string Purpose, PaidWith PaidWith, bool ReceiptKnown, bool ReceiptKept);

    /// <summary>Marks each row that is already in Expenses (same date, amount and paid to, any status, from any paper).</summary>
    public IReadOnlyList<string?> DuplicateNotes(PaperTemplate template, IReadOnlyList<KindRecord> records,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null)
    {
        if (existingExpenses is null) return records.Select(_ => (string?)null).ToList();
        var options = PaperOptions.Parse(template.OptionsJson);
        return records.Select(r =>
        {
            var p = Parse(r, options);
            return Application.Expenses.ExpenseMatcher.MatchesExisting(p.Amount, p.Date, p.PaidTo, existingExpenses, masker)
                ? "Already in Expenses" : (string?)null;
        }).ToList();
    }
}
