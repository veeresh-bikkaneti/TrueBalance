using Application.Interfaces;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>
/// Read-only views of the audit trail and the periods, for the report builders. They live here, in a ledger
/// namespace, so reports never touch period or audit entities and the ledger architecture guard stays tight.
/// </summary>
public static class LedgerReads
{
    /// <summary>Audit rows, newest first. Details are unmasked; the caller masks them.
    /// The entry and period ids stay on the row so the event-log report can name them.</summary>
    public static async Task<IReadOnlyList<AuditLogRow>> AuditRowsAsync(this ILedgerStore store, int take, CancellationToken ct = default)
        => (await store.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), take, ct))
            .Select(r => new AuditLogRow(r.OccurredAtUtc, r.Action.ToString(), r.Details, r.JournalEntryId, r.PeriodId))
            .ToArray();

    /// <summary>One event-log row for the report, newest first. The entry's own date is resolved here
    /// for rows that carry an entry, and the period name for rows that carry a period, so the report
    /// builder never touches a journal entry or a period itself. Details are unmasked; the caller masks them.</summary>
    public static async Task<IReadOnlyList<EventLogRow>> EventLogRowsAsync(this ILedgerStore store, CancellationToken ct = default)
    {
        var records = await store.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), int.MaxValue, ct);
        var periodNames = (await store.ListPeriodsAsync(ct)).ToDictionary(p => p.Id, p => p.Name);
        var entryDates = new Dictionary<Guid, DateOnly?>();
        var rows = new List<EventLogRow>();
        foreach (var r in records)
        {
            DateOnly? entryDate = null;
            if (r.JournalEntryId is { } entryId)
            {
                if (!entryDates.TryGetValue(entryId, out var date))
                {
                    date = (await store.FindEntryAsync(entryId, ct))?.Date;
                    entryDates[entryId] = date;
                }
                entryDate = date;
            }
            var periodName = r.PeriodId is { } periodId && periodNames.TryGetValue(periodId, out var name)
                ? name
                : string.Empty;
            rows.Add(new EventLogRow(r.OccurredAtUtc, entryDate, periodName, r.Action.ToString(), r.Details));
        }
        return rows;
    }

    /// <summary>Stored periods, earliest first.</summary>
    public static async Task<IReadOnlyList<PeriodView>> PeriodViewsAsync(this ILedgerStore store, CancellationToken ct = default)
        => (await store.ListPeriodsAsync(ct))
            .Select(p => new PeriodView(p.Id, p.Name, p.StartDate, p.EndDate, p.IsLocked))
            .ToArray();
}

/// <summary>One event-log report row: when the action happened, the entry's own date when the row
/// carries one, the period name when it carries one, and the action with its unmasked details.</summary>
public sealed record EventLogRow(DateTime OccurredAtUtc, DateOnly? EntryDate, string PeriodName, string Action, string Details);
