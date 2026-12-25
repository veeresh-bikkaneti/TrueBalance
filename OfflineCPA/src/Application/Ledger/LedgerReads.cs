using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>
/// Read-only views of the audit trail and the periods, for the report builders. They live here, in a ledger
/// namespace, so reports never touch period or audit entities and the ledger architecture guard stays tight.
/// </summary>
public static class LedgerReads
{
    /// <summary>Audit rows, newest first. Details are unmasked; the caller masks them.
    /// BG-161: the row carries human words only — the entry reference and period name
    /// when the row has them, never a raw GUID. One formatter builds the detail sentence
    /// so every action type renders the same way.</summary>
    public static async Task<IReadOnlyList<AuditLogRow>> AuditRowsAsync(this ILedgerStore store, int take, CancellationToken ct = default)
    {
        var records = await store.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), take, ct);
        var periodNames = (await store.ListPeriodsAsync(ct)).ToDictionary(p => p.Id, p => p.Name);
        var entryRefs = new Dictionary<Guid, string?>();
        var rows = new List<AuditLogRow>();
        foreach (var r in records)
        {
            string? entryRef = null;
            if (r.JournalEntryId is { } entryId)
            {
                if (!entryRefs.TryGetValue(entryId, out var reference))
                {
                    var entry = await store.FindEntryAsync(entryId, ct);
                    reference = JournalEntry.ShownReference(entry?.Reference, entry?.ReversesEntryId);
                    entryRefs[entryId] = reference;
                }
                entryRef = reference;
            }
            var periodName = r.PeriodId is { } periodId && periodNames.TryGetValue(periodId, out var name)
                ? name
                : null;
            var detail = FormatDetail(r, entryRef, periodName);
            rows.Add(new AuditLogRow(r.OccurredAtUtc, r.Action.ToString(), detail, entryRef, periodName));
        }
        return rows;
    }

    /// <summary>
    /// BG-161: one formatter for every action type's detail sentence. Human words only:
    /// the stored detail, plus the entry reference and period name in parentheses when
    /// the row carries them. No GUID appears here; the ids stay on the stored row and
    /// never reach the wire.
    /// </summary>
    internal static string FormatDetail(LedgerAuditRecord record, string? entryRef, string? periodName)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(record.Details)) parts.Add(record.Details);
        var qualifiers = new List<string>();
        if (!string.IsNullOrWhiteSpace(entryRef)) qualifiers.Add($"ref {entryRef}");
        if (!string.IsNullOrWhiteSpace(periodName)) qualifiers.Add(periodName);
        if (qualifiers.Count > 0) parts.Add($"({string.Join(", ", qualifiers)})");
        return string.Join(" ", parts);
    }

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
            .Select(p => new PeriodView(p.Id, p.Name, p.StartDate, p.EndDate, p.IsLocked, p.LockedAtUtc))
            .ToArray();
}

/// <summary>One event-log report row: when the action happened, the entry's own date when the row
/// carries one, the period name when it carries one, and the action with its unmasked details.</summary>
public sealed record EventLogRow(DateTime OccurredAtUtc, DateOnly? EntryDate, string PeriodName, string Action, string Details);
