using Application.Interfaces;
using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record CloseYearCommand(int Year, string LocalUserId, bool AllowUnimportedPapers = false);

public sealed record CloseYearResult(int Year, int PeriodsLocked, int UnpostedStagedRows);

public sealed record ReopenPeriodCommand(Guid PeriodId, string Confirmation, string LocalUserId, string Reason);

/// <summary>Wrong reopen phrase. The period is left as it was. Mapped to HTTP 409.</summary>
public sealed class PeriodReopenConflictException : Exception
{
    public PeriodReopenConflictException()
        : base("Type UNLOCK and the period name to reopen this period.")
    {
    }
}

public sealed record ReopenYearCommand(int Year, string Confirmation, string LocalUserId, string Reason);

public sealed record ReopenYearResult(int Year, int Reopened);

/// <summary>Wrong year reopen phrase. Every period is left as it was. Mapped to HTTP 409.</summary>
public sealed class YearReopenConflictException : Exception
{
    public YearReopenConflictException()
        : base("Type UNLOCK and the year to reopen this year.")
    {
    }
}

/// <summary>
/// Locks each calendar month of one year that is not already locked. A month with no period gets one first.
/// Refuses when posted debits and credits through 31 December do not match, and (BG-154) while
/// unimported papers sit in the inbox: each paper must be added or left out on purpose first.
/// Unposted staged rows are counted and never posted.
/// </summary>
public sealed class CloseYear
{
    private readonly ILedgerStore _store;
    private readonly IImportStore _imports;
    private readonly IPaperStore _papers;
    private readonly IClock _clock;
    private readonly IDomainEventDispatcher _dispatcher;

    public CloseYear(ILedgerStore store, IImportStore imports, IPaperStore papers, IClock clock, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _imports = imports;
        _papers = papers;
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

        // BG-154: the inbox must hold no unimported paper before the year locks. Each paper is
        // either added from the inbox or left out on purpose — the screen confirms every one and
        // sends AllowUnimportedPapers — so until then the close is refused and names the papers.
        // File names are stored masked; the endpoint masks the message once more on the way out.
        var unimported = (await _papers.ListAsync(ct)).Where(InboxRule.IsUnimported).ToList();
        if (unimported.Count > 0 && !command.AllowUnimportedPapers)
        {
            var names = string.Join(", ", unimported.Select(p => p.FileName));
            throw new LedgerRuleException(
                $"{unimported.Count} paper(s) in the inbox are not imported yet: {names}. " +
                "Add each paper from the inbox, or mark it left out on purpose, then close the year again.");
        }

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

    public const int MaxReasonLength = 200;

    /// <summary>TD-103: the change history says why. The caller masks it first.</summary>
    public static string ReopenReason(string? reason)
    {
        var text = (reason ?? string.Empty).Trim();
        if (text.Length == 0)
            throw new LedgerRuleException("Give a short reason for reopening.");
        return text.Length <= MaxReasonLength ? text
            : throw new LedgerRuleException($"Keep the reason to {MaxReasonLength} characters or fewer.");
    }

    public async Task HandleAsync(ReopenPeriodCommand command, CancellationToken ct = default)
    {
        var period = await _store.FindPeriodAsync(command.PeriodId, ct)
            ?? throw new LedgerRuleException($"Period {command.PeriodId} does not exist.");
        if (!string.Equals(command.Confirmation, PhraseFor(period.Name), StringComparison.Ordinal))
            throw new PeriodReopenConflictException();

        period.Reopen(ReopenReason(command.Reason));
        await _dispatcher.DispatchAsync(period.PullEvents(), command.LocalUserId, _clock.UtcNow, ct);
        await _store.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Reopens every locked period whose start date falls in one calendar year, when the caller
/// types UNLOCK plus the year. Each period goes through ReopenPeriod, so every reopen writes
/// its own PeriodReopened audit row. The typed phrase is the safety gate, exactly as for one period.
/// </summary>
public sealed class ReopenYear
{
    private readonly ILedgerStore _store;
    private readonly IClock _clock;
    private readonly IDomainEventDispatcher _dispatcher;

    public ReopenYear(ILedgerStore store, IClock clock, IDomainEventDispatcher dispatcher)
    {
        _store = store;
        _clock = clock;
        _dispatcher = dispatcher;
    }

    public static string PhraseFor(int year) => "UNLOCK " + year;

    public async Task<ReopenYearResult> HandleAsync(ReopenYearCommand command, CancellationToken ct = default)
    {
        if (command.Year is < 1 or > 9999)
            throw new LedgerRuleException("The reopen year must be a calendar year.");
        if (!string.Equals(command.Confirmation, PhraseFor(command.Year), StringComparison.Ordinal))
            throw new YearReopenConflictException();

        var reopen = new ReopenPeriod(_store, _clock, _dispatcher);
        var reopened = 0;
        foreach (var period in await _store.ListPeriodsAsync(ct))
        {
            if (!period.IsLocked || period.StartDate.Year != command.Year)
                continue;
            await reopen.HandleAsync(
                new ReopenPeriodCommand(period.Id, ReopenPeriod.PhraseFor(period.Name), command.LocalUserId, command.Reason), ct);
            reopened++;
        }

        return new ReopenYearResult(command.Year, reopened);
    }
}

public sealed record PeriodView(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsLocked, DateTime? LockedAtUtc = null);

/// <summary>
/// BG-161: one audit row as the screen shows it. Human words only: the action label,
/// the detail sentence, and the entry reference and period name when the row has them.
/// No GUIDs anywhere on the wire; the screen never renders a raw id.
/// </summary>
public sealed record AuditLogRow(DateTime OccurredAtUtc, string Action, string Details, string? EntryReference, string? PeriodName);

/// <summary>Stored periods, earliest first. Read only.</summary>
public sealed class ListPeriods
{
    private readonly ILedgerStore _store;

    public ListPeriods(ILedgerStore store) => _store = store;

    public async Task<IReadOnlyList<PeriodView>> HandleAsync(CancellationToken ct = default)
        => await _store.PeriodViewsAsync(ct);
}

/// <summary>The newest audit rows. Details are unmasked here; the caller masks them.</summary>
public sealed class GetAuditLog
{
    private readonly ILedgerStore _store;

    public GetAuditLog(ILedgerStore store) => _store = store;

    // shortcut: newest 500 rows, the screen filters this page by date and action.
    public async Task<IReadOnlyList<AuditLogRow>> HandleAsync(CancellationToken ct = default)
        => await _store.AuditRowsAsync(500, ct);
}
