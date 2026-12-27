using Domain.Enums;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Model;
using Application.Papers.Ports;
using Domain.Entities;

namespace Infrastructure.Papers.Kinds.Receipt;

/// <summary>
/// The receipt kind: a single proof of payment (PDF, saved web page or text). Rule-based detector and
/// template-mapped records. A receipt attaches as proof of payment to the expense or card line it
/// matches; with no match it creates an expense record that still needs a business purpose and a category.
/// The original stays sealed in the vault; only masked text is ever shown.
/// </summary>
public sealed class ReceiptKind(IPiiMasker? masker = null) : IPaperKind
{
    public const string KindId = Application.Papers.LinesAsColumns.ReceiptKindId;

    public string Id => KindId;
    public string DisplayName => "Receipt";
    public string DestinationLabel => "Goes to: Expenses, as proof of payment";
    public bool Enabled => true;

    public string AddLabel(int count) => $"Add {KindParsing.Count(count, "receipt")}";

    public IReadOnlyList<PaperField> Fields { get; } = new[]
    {
        new PaperField("date", true, "The day it was paid.", PaperFieldType.Date),
        new PaperField("paidTo", true, "Who was paid.", PaperFieldType.Text),
        new PaperField("amount", true, "How much was paid.", PaperFieldType.Amount),
        new PaperField("paymentMethod", false, "How it was paid, when the receipt says.", PaperFieldType.Text)
    };

    private static readonly string[] ReceiptWords = { "receipt", "thank you", "paid", "proof of payment" };
    private static readonly string[] PaidToWords = { "paid to", "payee", "vendor", "merchant", "store" };
    private static readonly string[] AmountWords = { "amount", "total", "amt" };
    private static readonly string[] DateWords = { "date", "paid on" };
    private static readonly string[] MethodWords = { "payment", "method", "paid with", "card", "cash" };

    public KindSuggestion Score(PaperDocument document)
    {
        var evidence = new List<string>();
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var headers = (table?.Headers ?? (IReadOnlyList<string>)Array.Empty<string>())
            .Select(h => h.Trim().ToLowerInvariant()).ToList();
        bool Has(string[] words) => headers.Any(h => words.Any(h.Contains));
        bool LineHas(string[] words) => document.Lines.Any(l => words.Any(w => l.Text.ToLowerInvariant().Contains(w)));

        var score = 0;
        // "Paid To" and "Paid With" headings name columns; they do not make a table a receipt.
        if (LineHas(ReceiptWords) || headers.Any(h => h.Contains("receipt"))) { score += 30; evidence.Add("Lines or headings mention a receipt or payment."); }
        if (Has(PaidToWords) || LineHas(PaidToWords)) { score += 25; evidence.Add("A \"paid to\" or merchant line."); }
        if (table is not null && Has(AmountWords)) { score += 20; evidence.Add("An amount column."); }
        else if (LineHas(AmountWords)) { score += 15; evidence.Add("An amount line."); }
        if (Has(DateWords) || LineHas(DateWords)) { score += 15; evidence.Add("A date."); }
        if (Has(MethodWords)) { score += 10; evidence.Add("A payment method."); }
        return new KindSuggestion(Math.Min(100, score), evidence);
    }

    public IReadOnlyList<KindRecord> BuildRecords(PaperDocument document, PaperTemplate template)
    {
        var table = document.Tables.OrderByDescending(t => t.Rows.Count).FirstOrDefault();
        var map = FieldMapEntry.ParseFieldMap(template.FieldMapJson);
        var columns = new Dictionary<string, int?>();
        foreach (var field in Fields)
        {
            map.TryGetValue(field.Name, out var entry);
            columns[field.Name] = table is null ? null : entry?.ResolveColumn(table.Headers);
        }

        var records = new List<KindRecord>();
        if (table is not null)
        {
            foreach (var row in table.Rows)
            {
                string? Cell(int? column) => column is { } c && c < row.Count ? row[c].Text : null;
                var values = Fields.ToDictionary(f => f.Name, f => Cell(columns[f.Name]) ?? string.Empty);
                if (string.IsNullOrWhiteSpace(values["date"]) && string.IsNullOrWhiteSpace(values["amount"])
                    && string.IsNullOrWhiteSpace(values["paidTo"]))
                    continue;
                if (KindParsing.IsTotalRow(row, values["date"]))
                    continue;
                records.Add(new KindRecord(values));
            }
        }
        // A receipt with no table: one record from the header lines (date / paid to / amount lines).
        if (records.Count == 0 && document.Lines.Count > 0)
        {
            var values = Fields.ToDictionary(f => f.Name, _ => string.Empty);
            foreach (var line in document.Lines)
            {
                // A "Label: value" line yields the value; the label is never a parsed field.
                var value = line.Text.Contains(':') ? line.Text.Split(':', 2)[1].Trim() : line.Text;
                var lower = line.Text.ToLowerInvariant();
                if (values["date"].Length == 0 && lower.Contains("date")) values["date"] = value;
                else if (values["paidTo"].Length == 0 && (lower.Contains("paid to") || lower.Contains("merchant") || lower.Contains("vendor") || lower.Contains("store"))) values["paidTo"] = value;
                else if (values["amount"].Length == 0 && (lower.Contains("total") || lower.Contains("amount"))) values["amount"] = value;
                else if (values["paymentMethod"].Length == 0 && (lower.Contains("payment") || lower.Contains("paid with"))) values["paymentMethod"] = value;
            }
            if (values.Values.Any(v => v.Length > 0)) records.Add(new KindRecord(values));
        }
        return records;
    }

    public IReadOnlyList<PaperCheck> Check(PaperDocument document, PaperTemplate template,
        IReadOnlyList<KindRecord> records, IReadOnlyList<StagedRow> existingRows,
        IReadOnlyList<ExpenseRecord>? existingExpenses = null, IReadOnlyList<MileageLogEntry>? existingTrips = null,
        AccountType? account = null)
    {
        var options = PaperOptions.Parse(template.OptionsJson);
        var parsed = records.Select(r => Parse(r, options)).ToList();
        var checks = new List<PaperCheck>();

        var matched = parsed.Count(p =>
        {
            var row = Application.Expenses.ExpenseMatcher.MatchStagedRow(Domain.Enums.PaidWith.BusinessCard, p.Amount, p.Date, p.PaidTo, existingRows, masker: masker);
            return row is not null;
        });
        checks.Add(parsed.Count == 0 || existingRows.Count == 0
            ? new PaperCheck("Already in your books", PaperCheckStatus.NotChecked,
                $"{parsed.Count} receipt(s) read; no statement rows to compare with yet.")
            : new PaperCheck("Already in your books", PaperCheckStatus.Passed,
            matched == 0
                ? $"{parsed.Count} receipt(s) read; none match a staged statement row yet."
                : $"{matched} of {parsed.Count} match a card line already in your books and will attach as proof of payment."));
        return checks;
    }

    public static ParsedReceipt Parse(KindRecord record, PaperOptions options)
    {
        var values = record.Values;
        if (!StatementKind.DateTryParse(values.GetValueOrDefault("date"), options, out var date))
            throw new PaperReadException("The receipt has no readable date.");
        if (!StatementKind.AmountTryParse(values.GetValueOrDefault("amount"), options, out var amount))
            throw new PaperReadException("The receipt has no readable amount.");
        return new ParsedReceipt(date, values.GetValueOrDefault("paidTo") ?? string.Empty, Math.Abs(amount),
            values.GetValueOrDefault("paymentMethod") ?? string.Empty);
    }

    public sealed record ParsedReceipt(DateOnly Date, string PaidTo, decimal Amount, string PaymentMethod);
}
