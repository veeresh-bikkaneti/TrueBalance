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
