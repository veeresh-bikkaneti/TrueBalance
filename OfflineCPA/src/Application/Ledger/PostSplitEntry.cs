using Application.Interfaces;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>One line of a split entry: the account, its signed amount, and the note a person reads on it.</summary>
public sealed record PostSplitEntryLine(Guid AccountId, decimal Amount, string? Memo);

public sealed record PostSplitEntryCommand(
    DateOnly Date, string Memo, IReadOnlyList<PostSplitEntryLine> Lines, string LocalUserId, string? Reference = null);

/// <summary>
/// Posts one balanced entry from a list of signed lines in the period covering the date.
/// Used by features outside the ledger namespace that must not touch Period themselves,
/// the same way <see cref="PostSimpleEntry"/> covers a two-line entry.
/// </summary>
public sealed class PostSplitEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
{
    public async Task<Guid> HandleAsync(PostSplitEntryCommand command, CancellationToken ct = default)
    {
        if (command.Lines.Count < 2)
            throw new LedgerRuleException("An entry needs at least two lines.");
        if (command.Lines.Sum(line => line.Amount) != 0)
            throw new LedgerRuleException("The lines of an entry must add up to zero.");

        await store.EnsureOpenForDateAsync(command.Date, ct);
        var period = await store.ForDateAsync(command.Date, ct);
        var postings = command.Lines.Select(line => new DraftPostingLine(line.AccountId, line.Amount, line.Memo)).ToList();
        var entryId = await new CreateDraftEntry(store, clock, masker, dispatcher).HandleAsync(
            new CreateDraftEntryCommand(command.Date, command.Memo, period.Id, postings, command.LocalUserId, command.Reference), ct);
        await new PostEntry(store, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(entryId, command.LocalUserId), ct);
        return entryId;
    }
}
