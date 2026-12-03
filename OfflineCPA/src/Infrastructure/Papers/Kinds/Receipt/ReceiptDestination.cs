using Application.Expenses;
using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Infrastructure.Papers.Kinds.Receipt;

/// <summary>
/// The receipt destination: a receipt attaches as proof of payment to the expense it matches, or to the
/// card line (staged row or posted entry) it matches; with no match it creates an expense record that
/// still needs a business purpose and a category. The original stays sealed in the vault.
/// </summary>
public sealed class ReceiptDestination(IExpenseStore expenses, IImportStore imports, ILedgerStore ledger, IClock clock)
    : IPaperKindDestination
{
    public string KindId => ReceiptKind.KindId;

    public async Task<AddPaperResult> DeliverAsync(IPaperKind kind, PaperRecord paper, PaperTemplate template,
        IReadOnlyList<KindRecord> records, Guid? bankAccountId, CancellationToken ct = default)
    {
        if (kind.Id != ReceiptKind.KindId)
            throw new LedgerRuleException("This kind of paper has no destination yet.");

        var options = PaperOptions.Parse(template.OptionsJson);
        var parsed = records.Select(r => ReceiptKind.Parse(r, options)).ToList();

        var allExpenses = await expenses.ListAsync(ct);
        var stagedRows = new List<StagedRow>();
        foreach (var batch in await imports.GetBatchesAsync(ct))
            stagedRows.AddRange(await imports.GetRowsAsync(batch.Id, ct));
        var from = parsed.Count > 0 ? parsed.Min(p => p.Date).AddDays(-ExpenseMatcher.DateWindowDays) : new DateOnly(1900, 1, 1);
        var to = parsed.Count > 0 ? parsed.Max(p => p.Date).AddDays(ExpenseMatcher.DateWindowDays) : new DateOnly(2100, 1, 1);
        var ledgerLines = await ledger.GetLedgerLinesAsync(from, to, ct);

        var added = 0;
        foreach (var p in parsed)
        {
            var existing = ExpenseMatcher.MatchExpense(p.Amount, p.Date, p.PaidTo, allExpenses);
            if (existing is not null)
            {
                existing.AttachReceipt(paper.Id);
                await expenses.SaveChangesAsync(ct);
                added++;
                continue;
            }

            var paidWith = p.PaymentMethod.ToLowerInvariant().Contains("cash") ? PaidWith.Cash : PaidWith.BusinessCard;
            var expense = ExpenseRecord.Stage(p.Date, p.PaidTo, p.Amount, string.Empty, paidWith,
                receiptKept: true, paper.Id, clock.UtcNow);
            expense.AttachReceipt(paper.Id);

            var row = ExpenseMatcher.MatchStagedRow(p.Amount, p.Date, p.PaidTo, stagedRows);
            if (row is not null) expense.AttachToStagedRow(row.Id);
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
