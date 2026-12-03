using Application.Expenses;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds.Expense;

/// <summary>
/// The expense report destination: confirmed rows become expense records. Each is matched against
/// staged statement rows and posted ledger lines (same amount, date within 3 days, payee similar);
/// a match attaches the expense to that line instead of creating a second entry.
/// </summary>
public sealed class ExpenseDestination(IExpenseStore expenses, IImportStore imports, ILedgerStore ledger, IClock clock)
    : IPaperKindDestination
{
    public string KindId => ExpenseReportKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, CancellationToken ct = default)
    {
        if (kind.Id != ExpenseReportKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var parsed = records.Select(r => ExpenseReportKind.Parse(r, options)).ToList();

        var stagedRows = new List<StagedRow>();
        foreach (var batch in await imports.GetBatchesAsync(ct))
            stagedRows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        var from = parsed.Count > 0 ? parsed.Min(p => p.Date).AddDays(-ExpenseMatcher.DateWindowDays) : new DateOnly(1900, 1, 1);
        var to = parsed.Count > 0 ? parsed.Max(p => p.Date).AddDays(ExpenseMatcher.DateWindowDays) : new DateOnly(2100, 1, 1);
        var ledgerLines = await ledger.GetLedgerLinesAsync(from, to, ct);

        var added = 0;
        foreach (var p in parsed)
        {
            var expense = ExpenseRecord.Stage(p.Date, p.PaidTo, p.Amount, p.Purpose, p.PaidWith,
                p.ReceiptKept || !p.ReceiptKnown, paper.Id, clock.UtcNow);

            var row = ExpenseMatcher.MatchStagedRow(p.Amount, p.Date, p.PaidTo, stagedRows);
            if (row is not null)
            {
                expense.AttachToStagedRow(row.Id);
            }
            else
            {
                var line = ExpenseMatcher.MatchLedgerLine(p.Amount, p.Date, p.PaidTo, ledgerLines);
                if (line is not null) expense.AttachToEntry(line.EntryId);
            }

            await expenses.AddAsync(expense, ct);
            added++;
        }

        return new AddPaperResult("expenses", paper.Id, added);
    }
}
