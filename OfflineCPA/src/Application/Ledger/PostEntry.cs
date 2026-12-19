using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record PostEntryCommand(Guid EntryId, string LocalUserId);

public sealed class PostEntry
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IPiiMasker _masker;
    private readonly IDomainEventDispatcher _dispatcher;

    public PostEntry(ILedgerStore store, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _clock = clock;
        _masker = masker;
        _dispatcher = dispatcher;
    }

    public async Task HandleAsync(PostEntryCommand command, CancellationToken ct = default)
    {
        var entry = await _store.FindEntryAsync(command.EntryId, ct)
            ?? throw new LedgerRuleException($"Entry {command.EntryId} does not exist.");
        var period = await _store.FindPeriodAsync(entry.PeriodId, ct)
            ?? throw new LedgerRuleException($"Period {entry.PeriodId} does not exist.");
        var now = _clock.UtcNow;

        try
        {
            BookPeriods.EnsurePeriodOpen(period);
            entry.Post(period, now);
        }
        catch (LedgerRuleException ex)
        {
            // A refused post leaves a row of its own, so the event log shows the attempt and its
            // reason. The audit write must never mask the original refusal.
            try
            {
                await _store.AppendAuditAsync(LedgerAuditRecord.For(
                    LedgerAction.PostRefused, LedgerAction.PostRefused.ToEventName(), command.LocalUserId, now,
                    entry.Id, period.Id, _masker.Mask(ex.Message)), ct);
                await _store.SaveChangesAsync(ct);
            }
            catch (Exception)
            {
                // The refusal rethrown below is the one the caller must see.
            }
            throw;
        }

        await _dispatcher.DispatchAsync(entry.PullEvents(), command.LocalUserId, now, ct);
        await _store.SaveChangesAsync(ct);
    }
}
