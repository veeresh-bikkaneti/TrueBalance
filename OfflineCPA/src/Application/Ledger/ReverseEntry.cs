using Application.Interfaces;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record ReverseEntryCommand(Guid EntryId, DateOnly ReversalDate, string Memo, string LocalUserId);

public sealed class ReverseEntry
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IPiiMasker _masker;
    private readonly IDomainEventDispatcher _dispatcher;

    private readonly IImportStore? _imports;

    // Opening balances never come from a statement row, so they pass no import store.
    public ReverseEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher,
        IImportStore? imports = null)
    {
        _imports = imports;
        _store = store;
        _clock = clock;
        _masker = masker;
        _dispatcher = dispatcher;
    }

    /// <returns>The id of the new reversing entry.</returns>
    public async Task<Guid> HandleAsync(ReverseEntryCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.Memo))
            throw new LedgerRuleException("A reversal requires a reason.");

        var entry = await _store.FindEntryAsync(command.EntryId, ct)
            ?? throw new LedgerRuleException($"Entry {command.EntryId} does not exist.");
        if (command.ReversalDate < entry.Date)
            throw new LedgerRuleException($"A reversal can't be dated before the entry it reverses ({entry.Date:yyyy-MM-dd}).");
        await _store.EnsureOpenForDateAsync(command.ReversalDate, ct);
        var period = await _store.ForDateAsync(command.ReversalDate, ct);
        var now = _clock.UtcNow;

        // Line memos are copied from the original entry, which masked them when it was drafted.
        var memo = _masker.Mask(command.Memo ?? string.Empty);

        var reversal = entry.Reverse(period, command.ReversalDate, memo, now);

        await _store.AddEntryAsync(reversal, ct);
        await ReleaseRowsAsync(entry.Id, ct);
        await _dispatcher.DispatchAsync(entry.PullEvents(), command.LocalUserId, now, ct);
        await _store.SaveChangesAsync(ct);
        return reversal.Id;
    }

    /// <summary>Every statement row that pointed at the reversed entry goes back to waiting, saved with the reversal.</summary>
    private async Task ReleaseRowsAsync(Guid entryId, CancellationToken ct)
    {
        if (_imports is null) return;
        var batches = await _imports.GetBatchesAsync(ct);
        var imported = batches.ToDictionary(b => b.Id, b => b.CreatedAtUtc);
        foreach (var batch in batches)
        {
            var rows = await _imports.GetRowsAsync(batch.Id, ct);
            foreach (var row in rows.Where(r => r.Status == StagedRowStatus.Posted && r.JournalEntryId == entryId))
            {
                row.Release();
                // The duplicate flag was overwritten by the post, so work it out again.
                var sameDay = await _imports.GetAccountRowsAsync(row.BankAccountId, row.Date, row.Date, ct);
                if (sameDay.Any(o => o.BatchId != row.BatchId && o.Amount == row.Amount && o.MatchKey == row.MatchKey
                        && o.Status != StagedRowStatus.Discarded && imported[o.BatchId] < imported[row.BatchId]))
                    row.FlagDuplicate();
            }
        }
    }
}
