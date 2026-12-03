using Application.Interfaces;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record LockPeriodCommand(Guid PeriodId, string LocalUserId);

public sealed class LockPeriod
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IDomainEventDispatcher _dispatcher;

    public LockPeriod(ILedgerStore store, IClock clock, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _clock = clock;
        _dispatcher = dispatcher;
    }

    public async Task HandleAsync(LockPeriodCommand command, CancellationToken ct = default)
    {
        var period = await _store.FindPeriodAsync(command.PeriodId, ct)
            ?? throw new LedgerRuleException($"Period {command.PeriodId} does not exist.");
        var now = _clock.UtcNow;

        period.Lock(now);

        await _dispatcher.DispatchAsync(period.PullEvents(), command.LocalUserId, now, ct);
        await _store.SaveChangesAsync(ct);
    }
}
