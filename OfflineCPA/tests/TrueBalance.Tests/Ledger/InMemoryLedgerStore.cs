using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// Plain-collection ILedgerStore for tests. Audit rows stay pending until
/// SaveChangesAsync, matching one unit of work. No member removes or mutates a row.
/// </summary>
public sealed class InMemoryLedgerStore : ILedgerStore
{
    private readonly Dictionary<Guid, JournalEntry> _entries = new();
    private readonly List<Period> _periods = new();
    private readonly Dictionary<Guid, Account> _accounts = new();
    private readonly List<LedgerAuditRecord> _audit = new();
    private readonly List<LedgerAuditRecord> _pendingAudit = new();

    public int SaveCount { get; private set; }

    // Committed rows only. Callers cannot touch the internal list.
    public IReadOnlyList<LedgerAuditRecord> AuditRecords => _audit.ToArray();

    // Test seeding helpers (not part of ILedgerStore).
    public void AddAccount(Account account) => _accounts[account.Id] = account;
    public void AddPeriod(Period period) => _periods.Add(period);

    public Task AddPeriodAsync(Period period, CancellationToken ct = default)
    {
        _periods.Add(period);
        return Task.CompletedTask;
    }

    public Task<JournalEntry?> FindEntryAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(_entries.TryGetValue(id, out var e) ? e : null);

    public Task AddEntryAsync(JournalEntry entry, CancellationToken ct = default)
    {
        _entries[entry.Id] = entry;
        return Task.CompletedTask;
    }

    public Task<Period?> FindPeriodAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(_periods.FirstOrDefault(p => p.Id == id));

    public Task<Period?> FindPeriodForDateAsync(DateOnly date, CancellationToken ct = default)
        => Task.FromResult(_periods.FirstOrDefault(p => p.Contains(date)));

    public Task<IReadOnlyList<Period>> ListPeriodsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Period>>(_periods.OrderBy(p => p.StartDate).ThenBy(p => p.Id).ToList());

    public Task<DateOnly?> FindLockedThroughAsync(CancellationToken ct = default)
        => Task.FromResult(_periods.Where(p => p.IsLocked).Max(p => (DateOnly?)p.EndDate));

    public Task<IReadOnlyList<AccountBalance>> GetAccountBalancesAsync(CancellationToken ct = default)
    {
        // Mirrors the ledger rule: entries that are Posted OR Reversed count.
        IReadOnlyList<AccountBalance> result = _entries.Values
            .Where(e => e.IsInLedger)
            .SelectMany(e => e.Postings)
            .GroupBy(p => p.AccountId)
            .Select(g =>
            {
                var acct = _accounts[g.Key];
                return new AccountBalance(g.Key, acct.Code, acct.Name, g.Sum(p => p.Amount));
            })
            .OrderBy(b => b.Code, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Account>>(_accounts.Values.OrderBy(a => a.Code, StringComparer.Ordinal).ToList());

    public Task<IReadOnlyList<LedgerLine>> GetLedgerLinesAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<LedgerLine>>(_entries.Values
            .Where(e => e.IsInLedger && e.Date >= from && e.Date <= to)
            .OrderBy(e => e.Date).ThenBy(e => e.CreatedAtUtc).ThenBy(e => e.Id)
            .SelectMany(e => e.Postings.Select(p => new LedgerLine(e.Date, e.Id, e.Memo, p.AccountId, p.Amount, e.Reference, e.ReversesEntryId, e.Status, e.PostedAtUtc, e.CreatedAtUtc)))
            .OrderBy(l => l.Date).ThenBy(l => l.CreatedAtUtc).ThenBy(l => l.EntryId).ThenBy(l => l.AccountId)
            .ToList());

    public Task AppendAuditAsync(LedgerAuditRecord record, CancellationToken ct = default)
    {
        _pendingAudit.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LedgerAuditRecord>> GetAuditRecordsAsync(IReadOnlyList<LedgerAction> actions, int take, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<LedgerAuditRecord>>(_audit.Concat(_pendingAudit)
            .Where(r => actions.Contains(r.Action))
            .OrderByDescending(r => r.OccurredAtUtc)
            .ThenByDescending(r => r.Id)
            .Take(take)
            .ToList());

    public Task<IReadOnlyDictionary<LedgerAction, int>> CountAuditRecordsByActionAsync(IReadOnlyList<LedgerAction> actions, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyDictionary<LedgerAction, int>>(_audit.Concat(_pendingAudit)
            .Where(r => actions.Contains(r.Action))
            .GroupBy(r => r.Action)
            .ToDictionary(g => g.Key, g => g.Count()));

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        _audit.AddRange(_pendingAudit);
        _pendingAudit.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }
}
