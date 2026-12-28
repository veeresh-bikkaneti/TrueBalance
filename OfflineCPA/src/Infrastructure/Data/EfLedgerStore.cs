using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfLedgerStore : ILedgerStore
{
    private readonly OfflineCPADbContext _db;

    public EfLedgerStore(OfflineCPADbContext db) => _db = db;

    public async Task<IReadOnlyList<BookLink>> ListBookLinksAsync(CancellationToken ct = default)
        => await _db.BookLinks.AsNoTracking().ToListAsync(ct);

    public Task<JournalEntry?> FindEntryAsync(Guid id, CancellationToken ct = default)
        => _db.JournalEntries.Include(e => e.Postings).FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task AddEntryAsync(JournalEntry entry, CancellationToken ct = default)
        => await _db.JournalEntries.AddAsync(entry, ct);

    public async Task<Period?> FindPeriodAsync(Guid id, CancellationToken ct = default)
        => _db.Periods.Local.FirstOrDefault(p => p.Id == id)
           ?? await _db.Periods.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<Period?> FindPeriodForDateAsync(DateOnly date, CancellationToken ct = default)
        => _db.Periods.Local.FirstOrDefault(p => p.Contains(date))
           ?? await _db.Periods.FirstOrDefaultAsync(p => p.StartDate <= date && date <= p.EndDate, ct);

    public async Task<DateOnly?> FindLockedThroughAsync(CancellationToken ct = default)
        => await _db.Periods.Where(p => p.IsLocked).OrderByDescending(p => p.EndDate)
            .Select(p => (DateOnly?)p.EndDate).FirstOrDefaultAsync(ct);

    public async Task AddPeriodAsync(Period period, CancellationToken ct = default)
        => await _db.Periods.AddAsync(period, ct);

    public async Task<IReadOnlyList<Period>> ListPeriodsAsync(CancellationToken ct = default)
        => await _db.Periods.OrderBy(p => p.StartDate).ThenBy(p => p.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<AccountBalance>> GetAccountBalancesAsync(CancellationToken ct = default)
    {
        // Posted and Reversed entries both count: a Reversed entry keeps its postings
        // and its reversing entry holds the negation (see docs/ledger.md).
        // EF Core's SQLite provider cannot translate decimal math (Sum here)
        // into SQL, so the rows are materialized first and summed in memory.
        // Postgres loses nothing by the same path.
        var rows = await (
                from p in _db.Postings
                join e in _db.JournalEntries on p.JournalEntryId equals e.Id
                join a in _db.Accounts on p.AccountId equals a.Id
                where e.Status == JournalEntryStatus.Posted || e.Status == JournalEntryStatus.Reversed
                select new { a.Id, a.Code, a.Name, p.Amount })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => new { r.Id, r.Code, r.Name })
            .OrderBy(g => g.Key.Code, StringComparer.Ordinal)
            .Select(g => new AccountBalance(g.Key.Id, g.Key.Code, g.Key.Name, g.Sum(x => x.Amount)))
            .ToList();
    }

    public async Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken ct = default)
        => await _db.Accounts.OrderBy(a => a.Code).ToListAsync(ct);

    public async Task<IReadOnlyList<LedgerLine>> GetLedgerLinesAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var rows = await _db.JournalEntries
            .Where(e => (e.Status == JournalEntryStatus.Posted || e.Status == JournalEntryStatus.Reversed)
                        && e.Date >= from && e.Date <= to)
            .Join(_db.Postings,
                e => e.Id,
                p => p.JournalEntryId,
                (e, p) => new { e.Date, e.Id, e.Memo, e.Reference, e.ReversesEntryId, e.Status, e.CreatedAtUtc, e.PostedAtUtc, p.AccountId, p.Amount })
            .OrderBy(r => r.Date).ThenBy(r => r.CreatedAtUtc).ThenBy(r => r.Id).ThenBy(r => r.AccountId)
            .ToListAsync(ct);

        // Reference is the JournalEntries.Reference column, not the memo and not the entry id.
        // BG-188: CreatedAtUtc gives same-date entries a stable posting order.
        return rows.Select(r => new LedgerLine(r.Date, r.Id, r.Memo, r.AccountId, r.Amount,
            JournalEntry.ShownReference(r.Reference, r.ReversesEntryId), r.ReversesEntryId, r.Status, r.PostedAtUtc, r.CreatedAtUtc)).ToList();
    }

    public async Task AppendAuditAsync(LedgerAuditRecord record, CancellationToken ct = default)
        => await _db.LedgerAuditRecords.AddAsync(record, ct);

    public async Task<IReadOnlyList<LedgerAuditRecord>> GetAuditRecordsAsync(IReadOnlyList<LedgerAction> actions, int take, CancellationToken ct = default)
        => await _db.LedgerAuditRecords
            .Where(r => actions.Contains(r.Action))
            .OrderByDescending(r => r.OccurredAtUtc)
            .ThenByDescending(r => r.Id)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<LedgerAction, int>> CountAuditRecordsByActionAsync(IReadOnlyList<LedgerAction> actions, CancellationToken ct = default)
        => (await _db.LedgerAuditRecords
            .Where(r => actions.Contains(r.Action))
            .GroupBy(r => r.Action)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct))
            .ToDictionary(r => r.Key, r => r.Count);

    public Task SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);
}
