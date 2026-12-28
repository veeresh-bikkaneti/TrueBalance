using Application.Interfaces;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record DraftPostingLine(Guid AccountId, decimal Amount, string? Memo)
{
    /// <summary>
    /// A line from a signed amount, or from a debit and credit column. With columns, both are
    /// zero or more and exactly one holds a figure (BG-157, decision 2).
    /// </summary>
    public static DraftPostingLine FromRequest(Guid accountId, decimal? amount, decimal? debit, decimal? credit, string? memo)
    {
        if (debit is null && credit is null)
            return new(accountId, amount ?? 0m, memo);

        var (left, right) = (debit ?? 0m, credit ?? 0m);
        if (left < 0m || right < 0m)
            throw new LedgerRuleException("Use the other column instead of a negative amount.");
        if (left != 0m && right != 0m)
            throw new LedgerRuleException("Enter either a debit or a credit on a line, not both.");
        if (left == 0m && right == 0m)
            throw new LedgerRuleException("Enter a debit or a credit on each line.");
        if (amount is not null && amount != left - right)
            throw new LedgerRuleException("The amount does not match the debit and credit.");
        return new(accountId, left - right, memo);
    }
}

public sealed record CreateDraftEntryCommand(
    DateOnly Date, string Memo, Guid PeriodId, IReadOnlyList<DraftPostingLine> Lines, string LocalUserId,
    string? Reference = null);

public sealed class CreateDraftEntry
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IPiiMasker _masker;
    private readonly IDomainEventDispatcher _dispatcher;

    public CreateDraftEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _clock = clock;
        _masker = masker;
        _dispatcher = dispatcher;
    }

    public async Task<Guid> HandleAsync(CreateDraftEntryCommand command, CancellationToken ct = default)
    {
        // Shared period-lock guard before creating or staging any period/entry.
        if (command.PeriodId == Guid.Empty)
            await _store.EnsureOpenForDateAsync(command.Date, ct);
        else
            await _store.EnsurePeriodOpenAsync(command.PeriodId, ct);

        // No period id means "the period that covers the date", which is what the screen sends.
        var period = command.PeriodId == Guid.Empty
            ? await _store.ForDateAsync(command.Date, ct)
            : await _store.FindPeriodAsync(command.PeriodId, ct)
              ?? throw new LedgerRuleException($"Period {command.PeriodId} does not exist.");
        var now = _clock.UtcNow;
        var postings = (command.Lines ?? Array.Empty<DraftPostingLine>())
            .Select(l => Posting.Create(l.AccountId, l.Amount, l.Memo is null ? null : _masker.Mask(l.Memo)))
            .ToList();
        // A missing memo becomes empty so the entry raises its own "memo is required" rule.
        var memo = _masker.Mask(command.Memo ?? string.Empty);
        var reference = string.IsNullOrWhiteSpace(command.Reference)
            ? null
            : _masker.Mask(command.Reference.Trim());
        var entry = JournalEntry.CreateDraft(command.Date, memo, period, postings, now, reference);

        await _store.AddEntryAsync(entry, ct);
        await _dispatcher.DispatchAsync(entry.PullEvents(), command.LocalUserId, now, ct);
        await _store.SaveChangesAsync(ct);
        return entry.Id;
    }
}
