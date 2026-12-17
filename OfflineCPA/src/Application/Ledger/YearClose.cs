using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record CloseYearCommand(int Year, string LocalUserId);

public sealed record CloseYearResult(int Year, int PeriodsLocked, int UnpostedStagedRows);

public sealed record ReopenPeriodCommand(Guid PeriodId, string Confirmation, string LocalUserId);

/// <summary>Wrong reopen phrase. The period is left as it was. Mapped to HTTP 409.</summary>
public sealed class PeriodReopenConflictException : Exception
{
    public PeriodReopenConflictException()
        : base("Type UNLOCK and the period name to reopen this period.")
    {
    }
}

/// <summary>
/// Locks each calendar month of one year that is not already locked. A month with no period gets one first.
/// Refuses when posted debits and credits through 31 December do not match.
/// Unposted staged rows are counted and never posted.
/// </summary>
public sealed class CloseYear
{
    private readonly ILedgerStore _store;
    private readonly IImportStore _imports;
    private readonly IClock _clock;
    private readonly IDomainEventDispatcher _dispatcher;

    public CloseYear(ILedgerStore store, IImportStore imports, IClock clock, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _imports = imports;
        _clock = clock;
        _dispatcher = dispatcher;
    }

    public async Task<CloseYearResult> HandleAsync(CloseYearCommand command, CancellationToken ct = default)
    {
        if (command.Year is < 1 or > 9999)
            throw new LedgerRuleException("The close year must be a calendar year.");

        var lines = await _store.GetLedgerLinesAsync(DateOnly.MinValue, new DateOnly(command.Year, 12, 31), ct);
        decimal debits = 0m, credits = 0m;
        foreach (var line in lines)
        {
            if (line.Amount > 0m)
                debits += line.Amount;
            else if (line.Amount < 0m)
                credits -= line.Amount;
        }

        if (debits != credits)
            throw new LedgerRuleException(
                $"The trial balance does not balance; debits {debits:0.00} do not equal credits {credits:0.00}.");

        // An empty month has no period yet. BookPeriods makes it the same way posting does, so the
        // lock below covers all twelve months. After the balance check, so a refused close stages nothing.
        var periods = new List<Period>();
        var seen = new HashSet<Guid>();
        for (var month = 1; month <= 12; month++)
        {
            var period = await _store.ForDateAsync(new DateOnly(command.Year, month, 1), ct);
            if (seen.Add(period.Id))
                periods.Add(period);
        }

        var unposted = await CountUnpostedAsync(ct);
        var now = _clock.UtcNow;
        var locked = 0;
        foreach (var period in periods)
        {
            if (period.IsLocked)
                continue;
            period.Lock(now);
            await _dispatcher.DispatchAsync(period.PullEvents(), command.LocalUserId, now, ct);
            locked++;
        }

        await _store.SaveChangesAsync(ct);
        return new CloseYearResult(command.Year, locked, unposted);
    }

    private async Task<int> CountUnpostedAsync(CancellationToken ct)
    {
        var count = 0;
        foreach (var batch in await _imports.GetBatchesAsync(ct))
        {
            var rows = await _imports.GetRowsAsync(batch.Id, ct);
            count += rows.Count(r => r.Status is StagedRowStatus.Pending or StagedRowStatus.Duplicate);
        }

        return count;
    }
}

/// <summary>Reopens one locked period when the caller types UNLOCK plus that period's name.</summary>
public sealed class ReopenPeriod
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IDomainEventDispatcher _dispatcher;

    public ReopenPeriod(ILedgerStore store, IClock clock, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _clock = clock;
        _dispatcher = dispatcher;
    }

    public static string PhraseFor(string periodName) => "UNLOCK " + periodName;

    public async Task HandleAsync(ReopenPeriodCommand command, CancellationToken ct = default)
    {
        var period = await _store.FindPeriodAsync(command.PeriodId, ct)
            ?? throw new LedgerRuleException($"Period {command.PeriodId} does not exist.");
        if (!string.Equals(command.Confirmation, PhraseFor(period.Name), StringComparison.Ordinal))
            throw new PeriodReopenConflictException();

        period.Reopen();
        await _dispatcher.DispatchAsync(period.PullEvents(), command.LocalUserId, _clock.UtcNow, ct);
        await _store.SaveChangesAsync(ct);
    }
}

public sealed record PeriodView(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsLocked);

public sealed record AuditLogRow(DateTime OccurredAtUtc, string Action, string Details);

/// <summary>Stored periods, earliest first. Read only.</summary>
public sealed class ListPeriods
{
    private readonly ILedgerStore _store;

    public ListPeriods(ILedgerStore store) => _store = store;

    public async Task<IReadOnlyList<PeriodView>> HandleAsync(CancellationToken ct = default)
        => (await _store.ListPeriodsAsync(ct))
            .Select(p => new PeriodView(p.Id, p.Name, p.StartDate, p.EndDate, p.IsLocked))
            .ToArray();
}

/// <summary>The newest audit rows. Details are unmasked here; the caller masks them.</summary>
public sealed class GetAuditLog
{
    private readonly ILedgerStore _store;

    public GetAuditLog(ILedgerStore store) => _store = store;

    // shortcut: newest 500 rows, the screen filters this page by date and action.
    public async Task<IReadOnlyList<AuditLogRow>> HandleAsync(CancellationToken ct = default)
        => (await _store.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 500, ct))
            .Select(r => new AuditLogRow(r.OccurredAtUtc, r.Action.ToString(), r.Details))
            .ToArray();
}
