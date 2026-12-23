namespace Application.Reconciliation;

/// <summary>
/// One finished bank reconciliation (TD-069): the account, the statement period, the ending
/// balance the owner keyed in from the statement, and the ledger lines they ticked as cleared.
/// A plain record, not an EF entity — how (or whether) it is persisted is the host's choice;
/// the use case returns it and writes the audit row. Every money figure is a decimal.
/// </summary>
public sealed record ReconciliationRecord(
    Guid Id,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    Guid? PeriodId,
    string? PeriodName,
    DateOnly StatementEndDate,
    decimal StatementEndingBalance,
    decimal ClearedSum,
    decimal Difference,
    IReadOnlyList<Guid> ClearedEntryIds,
    DateTime FinishedAtUtc);

/// <summary>
/// Confirmation that one reconciliation was undone (TD-069): the account, the statement end date
/// the owner undid, and when. A plain record, not an EF entity, like <see cref="ReconciliationRecord"/>;
/// the use case returns it and writes the audit row.
/// </summary>
public sealed record ReconciliationUndoRecord(
    Guid Id,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    Guid? PeriodId,
    string? PeriodName,
    DateOnly StatementEndDate,
    DateTime UndoneAtUtc);

/// <summary>
/// BG-237: whether the statement period containing the end date is reconciled (its newest
/// marker is a finish). A plain record, not an EF entity, like the records above; the screen
/// reads it to show the undo button, and the edit protection reads the same markers.
/// </summary>
public sealed record ReconciliationStatus(
    Guid AccountId,
    DateOnly StatementEndDate,
    bool Reconciled);
