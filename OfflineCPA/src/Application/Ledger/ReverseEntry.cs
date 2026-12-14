using Application.Interfaces;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record ReverseEntryCommand(Guid EntryId, DateOnly ReversalDate, string Memo, string LocalUserId);

public sealed class ReverseEntry
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IPiiMasker _masker;
    private readonly IDomainEventDispatcher _dispatcher;

    public ReverseEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
    {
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
        var period = await _store.ForDateAsync(command.ReversalDate, ct);
        var now = _clock.UtcNow;

        // Line memos are copied from the original entry, which masked them when it was drafted.
        var memo = _masker.Mask(command.Memo ?? string.Empty);

        var reversal = entry.Reverse(period, command.ReversalDate, memo, now);

        await _store.AddEntryAsync(reversal, ct);
        await _dispatcher.DispatchAsync(entry.PullEvents(), command.LocalUserId, now, ct);
        await _store.SaveChangesAsync(ct);
        return reversal.Id;
    }
}
