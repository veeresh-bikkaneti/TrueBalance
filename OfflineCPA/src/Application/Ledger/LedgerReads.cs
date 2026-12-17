using Application.Interfaces;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>
/// Read-only views of the audit trail and the periods, for the report builders. They live here, in a ledger
/// namespace, so reports never touch period or audit entities and the ledger architecture guard stays tight.
/// </summary>
public static class LedgerReads
{
    /// <summary>Audit rows, newest first. Details are unmasked; the caller masks them.</summary>
    public static async Task<IReadOnlyList<AuditLogRow>> AuditRowsAsync(this ILedgerStore store, int take, CancellationToken ct = default)
        => (await store.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), take, ct))
            .Select(r => new AuditLogRow(r.OccurredAtUtc, r.Action.ToString(), r.Details))
            .ToArray();

    /// <summary>Stored periods, earliest first.</summary>
    public static async Task<IReadOnlyList<PeriodView>> PeriodViewsAsync(this ILedgerStore store, CancellationToken ct = default)
        => (await store.ListPeriodsAsync(ct))
            .Select(p => new PeriodView(p.Id, p.Name, p.StartDate, p.EndDate, p.IsLocked))
            .ToArray();
}
