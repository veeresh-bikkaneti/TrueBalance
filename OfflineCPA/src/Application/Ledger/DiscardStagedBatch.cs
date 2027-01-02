using Application.Imports;
using Application.Interfaces;
using Application.Papers;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>
/// Throws away a wrongly staged batch so its stored document can be imported again.
/// Lives with the ledger because it has to ask whether posted entries still stand.
/// </summary>
public sealed class DiscardStagedBatch(IImportStore store, ILedgerStore ledger, IExpenseStore expenses, IClock clock,
    IPiiMasker? masker = null, PaperCopies? copies = null)
{
    /// <returns>The number of rows discarded.</returns>
    public async Task<int> HandleAsync(Guid batchId, CancellationToken ct = default)
    {
        var batch = await store.FindBatchAsync(batchId, ct)
            ?? throw new LedgerRuleException("The import batch does not exist.");
        var rows = await store.GetRowsAsync(batchId, ct);

        var standing = 0;
        foreach (var row in rows.Where(r => r.Status == StagedRowStatus.Posted))
        {
            var entry = row.JournalEntryId is { } id ? await ledger.FindEntryAsync(id, ct) : null;
            if (entry?.Status != JournalEntryStatus.Reversed) standing++;
        }
        if (standing > 0)
            throw new LedgerRuleException(
                $"Reverse the posted entries from this batch first. Rows still posted: {standing}.");

        // Asked before the rows go: which waiting expenses does a posted line already cover?
        var (allRows, lines, allExpenses, links) = await TransferGuard.LoadAsync(store, ledger, expenses, ct);
        var booked = TransferGuard.FindBookedEntries(allExpenses, allRows, lines, masker, links);

        batch.Reset(clock.UtcNow);
        foreach (var row in rows) row.Discard();
        await ReleaseExpensesAsync(rows, allExpenses, booked, ct);
        if (copies is not null) await copies.FreeCopiesAsync(batch.DocumentId, ct);
        // Every store shares one unit of work: the discard, the released expenses and the freed copies save together or not at all.
        await store.SaveChangesAsync(ct);
        return rows.Count;
    }

    /// <summary>
    /// BG-300: an expense must not stay matched to a line that will never post. When the discarded line only
    /// repeated one that is posted, the expense moves to the posted entry instead of losing its match.
    /// </summary>
    private async Task ReleaseExpensesAsync(IReadOnlyList<StagedRow> rows, IReadOnlyList<ExpenseRecord> allExpenses,
        IReadOnlyDictionary<Guid, Guid> booked, CancellationToken ct)
    {
        var rowIds = rows.Select(r => r.Id).ToHashSet();
        var entryIds = rows.Where(r => r.JournalEntryId is not null).Select(r => r.JournalEntryId!.Value).ToHashSet();
        foreach (var expense in allExpenses)
        {
            if (expense.Status != ExpenseStatus.Matched) continue;
            var held = (expense.MatchedStagedRowId is { } rowId && rowIds.Contains(rowId))
                || (expense.MatchedEntryId is { } entryId && entryIds.Contains(entryId));
            if (!held) continue;
            if (booked.TryGetValue(expense.Id, out var postedEntry)) expense.AttachToEntry(postedEntry);
            else expense.ReleaseMatch();
            await ExpenseTripAudit.ExpenseChangedAsync(ledger, clock, expense, ["card line discarded"], ct);
        }
    }
}
