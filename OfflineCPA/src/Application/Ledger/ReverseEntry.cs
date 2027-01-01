using Application.GuidedMoney;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record ReverseEntryCommand(Guid EntryId, DateOnly ReversalDate, string Memo, string LocalUserId, bool UnlinkingNow = false);

public sealed class ReverseEntry
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IPiiMasker _masker;
    private readonly IDomainEventDispatcher _dispatcher;

    private readonly IImportStore? _imports;
    private readonly IExpenseStore? _expenses;

    // Opening balances never come from a statement row, so they pass no import store.
    public ReverseEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher,
        IImportStore? imports = null, IExpenseStore? expenses = null)
    {
        _expenses = expenses;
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
        // Reversing only the deposit would leave its move to Healthcare behind, and the other way round.
        if (!command.UnlinkingNow && await HoldsInsuranceAsync(entry.Id, ct))
            throw new LedgerRuleException("This entry is part of an expense paid back by insurance. On the Expenses screen, change \"Reimbursed by insurance?\" to No first.");
        await RefuseWhileFollowedUpAsync(entry.Id, ct);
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

    /// <summary>True for a linked deposit, for its move to Healthcare, and for the entry of the expense it paid back.</summary>
    private async Task<bool> HoldsInsuranceAsync(Guid entryId, CancellationToken ct)
    {
        foreach (var link in (await _store.ListBookLinksAsync(ct)).Where(l => l.Role == LinkRole.Tag))
        {
            if (link.EntryId == entryId || link.ReclassEntryId == entryId) return true;
            if (_expenses is null || await _expenses.FindAsync(link.SourceId, ct) is not { } expense) continue;
            if (await ExpenseInsurance.EntryOfAsync(expense, _imports, ct) == entryId) return true;
        }
        return false;
    }

    /// <summary>
    /// A live follow-up blocks the reversal of the entry it points at: the deposit it earned or bounced, or the chargeback it won.
    /// A deposit that was earned and then bounced also blocks its earned entry, until the bounce is reversed.
    /// </summary>
    private async Task RefuseWhileFollowedUpAsync(Guid entryId, CancellationToken ct)
    {
        var links = await _store.ListBookLinksAsync(ct);
        foreach (var link in links.Where(l => l.SourceId == entryId
            && l.Source is (CustomerMoneyRules.DepositEarnedSource or CustomerMoneyRules.BouncedSource or CustomerMoneyRules.ChargebackWonSource)).ToList())
        {
            if (await IsLiveAsync(link.EntryId, ct))
                throw new LedgerRuleException("This entry has a follow-up that is still live (earned, bounced or won). " +
                    "Reverse that follow-up first, on the Ledger screen.");
        }

        var earnedDeposits = links.Where(l => l.EntryId == entryId && l.Source == CustomerMoneyRules.DepositEarnedSource)
            .Select(l => l.SourceId).ToList();
        foreach (var link in links.Where(l => l.Source == CustomerMoneyRules.BouncedSource && earnedDeposits.Contains(l.SourceId)).ToList())
        {
            if (await IsLiveAsync(link.EntryId, ct))
                throw new LedgerRuleException("This deposit was bounced after it was marked earned. " +
                    "Reverse the bounced payment first, on the Ledger screen.");
        }
    }

    private async Task<bool> IsLiveAsync(Guid entryId, CancellationToken ct) =>
        (await _store.FindEntryAsync(entryId, ct))?.Status == JournalEntryStatus.Posted;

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
