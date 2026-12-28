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
    /// <summary>End date of the latest locked period, or null when nothing is locked.</summary>
    Task<DateOnly?> FindLockedThroughAsync(CancellationToken ct = default);
    /// <summary>Stages a new period. It is stored by the next save, and the two lookups above already see it.</summary>
    Task AddPeriodAsync(Period period, CancellationToken ct = default);
    Task<IReadOnlyList<AccountBalance>> GetAccountBalancesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default);
    /// <summary>Posted and reversed ledger lines in the date range, flattened for read-only reports. Reference is JournalEntries.Reference.</summary>
    Task<IReadOnlyList<LedgerLine>> GetLedgerLinesAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
    Task AppendAuditAsync(LedgerAuditRecord record, CancellationToken ct = default);
    /// <summary>Audit rows for the given actions, newest first, at most <paramref name="take"/> rows.</summary>
    Task<IReadOnlyList<LedgerAuditRecord>> GetAuditRecordsAsync(IReadOnlyList<LedgerAction> actions, int take, CancellationToken ct = default);
    /// <summary>Count of audit rows per action over all rows, not just the returned page.</summary>
    Task<IReadOnlyDictionary<LedgerAction, int>> CountAuditRecordsByActionAsync(IReadOnlyList<LedgerAction> actions, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Entries recorded from a feature screen. A store with no links table holds none.</summary>
    Task<IReadOnlyList<BookLink>> ListBookLinksAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<BookLink>>([]);
}

public sealed record AccountBalance(Guid AccountId, string Code, string Name, decimal Balance);

/// <summary>One posted ledger line flattened for reports: the signed amount is positive for a debit, negative for a credit. Reference is JournalEntries.Reference when one was set. ReversesEntryId is set only on a reversal. CreatedAtUtc orders same-date entries in posting order (BG-188).</summary>
public sealed record LedgerLine(DateOnly Date, Guid EntryId, string Memo, Guid AccountId, decimal Amount, string? Reference = null, Guid? ReversesEntryId = null, JournalEntryStatus Status = JournalEntryStatus.Posted, DateTime? PostedAtUtc = null, DateTime CreatedAtUtc = default);
