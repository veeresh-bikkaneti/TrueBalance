using Application.Interfaces;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record PostSimpleEntryCommand(
    DateOnly Date, string Memo, Guid DebitAccountId, Guid CreditAccountId, decimal Amount, string? LineMemo, string LocalUserId,
    string? Reference = null);

/// <summary>
/// Posts one balanced two-line entry (debit +amount, credit -amount) in the period covering the date.
/// Used by features outside the ledger namespace that must not touch Period themselves.
/// </summary>
public sealed class PostSimpleEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
{
    public async Task<Guid> HandleAsync(PostSimpleEntryCommand command, CancellationToken ct = default)
    {
        if (command.Amount <= 0m)
            throw new LedgerRuleException("Amount must be greater than zero.");
        Money.Validated(command.Amount, "Amount");
        await store.EnsureOpenForDateAsync(command.Date, ct);
        var period = await store.ForDateAsync(command.Date, ct);
        var create = new CreateDraftEntry(store, clock, masker, dispatcher);
        var entryId = await create.HandleAsync(new CreateDraftEntryCommand(
            command.Date, command.Memo, period.Id,
            new[]
            {
                new DraftPostingLine(command.DebitAccountId, command.Amount, command.LineMemo),
                new DraftPostingLine(command.CreditAccountId, -command.Amount, command.LineMemo)
            }, command.LocalUserId, command.Reference), ct);
        await new PostEntry(store, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(entryId, command.LocalUserId), ct);
        return entryId;
    }
}
