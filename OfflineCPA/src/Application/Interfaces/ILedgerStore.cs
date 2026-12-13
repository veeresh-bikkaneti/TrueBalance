using Domain.Entities;
using Domain.Enums;

namespace Application.Interfaces;

public interface ILedgerStore
{
    Task<JournalEntry?> FindEntryAsync(Guid id, CancellationToken ct = default);
    Task AddEntryAsync(JournalEntry entry, CancellationToken ct = default);
    Task<Period?> FindPeriodAsync(Guid id, CancellationToken ct = default);
    Task<Period?> FindPeriodForDateAsync(DateOnly date, CancellationToken ct = default);
    /// <summary>Every period already stored, earliest start first. Reads the existing table.</summary>
    Task<IReadOnlyList<Period>> ListPeriodsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AccountBalance>> GetAccountBalancesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default);
    /// <summary>Posted and reversed ledger lines in the date range, flattened for read-only reports.</summary>
    Task<IReadOnlyList<LedgerLine>> GetLedgerLinesAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
    Task AppendAuditAsync(LedgerAuditRecord record, CancellationToken ct = default);
    /// <summary>Audit rows for the given actions, newest first, at most <paramref name="take"/> rows.</summary>
    Task<IReadOnlyList<LedgerAuditRecord>> GetAuditRecordsAsync(IReadOnlyList<LedgerAction> actions, int take, CancellationToken ct = default);
    /// <summary>Count of audit rows per action over all rows, not just the returned page.</summary>
    Task<IReadOnlyDictionary<LedgerAction, int>> CountAuditRecordsByActionAsync(IReadOnlyList<LedgerAction> actions, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public sealed record AccountBalance(Guid AccountId, string Code, string Name, decimal Balance);

/// <summary>One posted ledger line flattened for reports: the signed amount is positive for a debit, negative for a credit.</summary>
public sealed record LedgerLine(DateOnly Date, Guid EntryId, string Memo, Guid AccountId, decimal Amount);
