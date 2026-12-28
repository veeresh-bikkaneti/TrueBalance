using Infrastructure.Services;
using Application.Backups;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Backups;

/// <summary>A books key store that holds one key given to it (a staged restore copy).</summary>
public sealed class StaticBooksKeyStore(byte[] key) : IBooksKeyStore
{
    private byte[]? _key = key.ToArray();

    public byte[]? GetKey() => _key?.ToArray();

    public void RewrapWithVault()
    {
    }

    public void Forget()
    {
        if (_key is not null)
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(_key);
            _key = null;
        }
    }
}

/// <summary>
/// Reads the books summary (counts, locked periods, balances) from the live store
/// or from a staged copy opened with the backup's own books key. Reads only; the
/// restore migrates the staged copy through the existing migrations.
/// </summary>
public sealed class EfBooksSummaryStore(OfflineCPADbContext liveDb, IBackupPaths paths, ITaxMapCatalog maps) : IBooksSummaryStore
{
    public string LatestSchemaId() => liveDb.Database.GetMigrations().Last();

    public IReadOnlyList<string> KnownSchemaIds() => liveDb.Database.GetMigrations().ToList();

    public async Task BringStagedUpToDateAsync(string stagedRoot, byte[] booksKey, CancellationToken ct = default)
    {
        await using var db = OpenStaged(stagedRoot, booksKey);
        db.Database.Migrate(); // to the latest migration this app knows
        var seeder = new JsonChartOfAccountsSeeder(db, maps);
        var book = await db.BookSettings.SingleOrDefaultAsync(ct);
        if (book is not null && seeder.SupportedKinds.Contains(book.Chart))
        {
            await seeder.SeedAsync(book.Chart, book.TaxYear, ct);
        }
    }

    public async Task<BackupBooksSummary> ReadStagedSummaryAsync(string stagedRoot, byte[] booksKey, CancellationToken ct = default)
    {
        // Await before dispose. Returning the task under using closes the file while the read is still running.
        await using var db = OpenStaged(stagedRoot, booksKey);
        return await ReadAsync(db, Path.Combine(stagedRoot, "user-assets"), ct);
    }

    public Task<BackupBooksSummary> ReadLiveSummaryAsync(CancellationToken ct = default) =>
        ReadAsync(liveDb, paths.UploadsFolder, ct);

    public async Task<BackupBooksSummary> ReadRestoredLiveAsync(byte[] booksKey, CancellationToken ct = default)
    {
        // Await before dispose. Returning the task under using closes the file while the read is still running.
        await using var db = OpenLiveWithKey(booksKey);
        return await ReadAsync(db, paths.UploadsFolder, ct);
    }

    public async Task AppendAuditToRestoredAsync(byte[] booksKey, LedgerAuditRecord record, CancellationToken ct = default)
    {
        await using var db = OpenLiveWithKey(booksKey);
        db.LedgerAuditRecords.Add(record);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<RemovedEntryRow>> ReadRemovedEntriesAsync(IReadOnlySet<Guid> removedIds, CancellationToken ct = default)
    {
        var entries = await liveDb.JournalEntries
            .Include(e => e.Postings)
            .Where(e => removedIds.Contains(e.Id))
            .ToListAsync(ct);
        var accounts = await liveDb.Accounts.ToDictionaryAsync(a => a.Id, ct);
        var rows = new List<RemovedEntryRow>();
        foreach (var entry in entries)
        {
            foreach (var posting in entry.Postings)
            {
                accounts.TryGetValue(posting.AccountId, out var account);
                rows.Add(new RemovedEntryRow(
                    entry.Date, entry.Id, entry.Memo, account?.Code ?? string.Empty,
                    account?.Name ?? string.Empty, entry.Status.ToString(), entry.ReversesEntryId, entry.ReversedByEntryId,
                    posting.Amount > 0m ? posting.Amount : 0m,
                    posting.Amount < 0m ? -posting.Amount : 0m));
            }
        }

        return rows;
    }

    public async Task<IReadOnlyList<LedgerAuditRecord>> ReadLiveAuditNewerThanAsync(DateTime? newestUtc, CancellationToken ct = default)
    {
        // >= so a row written in the same second as the backup's newest row is carried too;
        // AppendAuditRowsToRestoredAsync skips ids the restored books already have.
        var query = liveDb.LedgerAuditRecords.OrderBy(r => r.OccurredAtUtc).ThenBy(r => r.Id).AsQueryable();
        if (newestUtc is { } watermark)
        {
            query = query.Where(r => r.OccurredAtUtc >= watermark).AsQueryable();
        }

        return await query.ToListAsync(ct);
    }

    public async Task AppendAuditRowsToRestoredAsync(byte[] booksKey, IReadOnlyList<LedgerAuditRecord> rows, CancellationToken ct = default)
    {
        if (rows.Count == 0)
        {
            return;
        }

        await using var db = OpenLiveWithKey(booksKey);
        var existingIds = (await db.LedgerAuditRecords.Select(r => r.Id).ToListAsync(ct)).ToHashSet();
        db.LedgerAuditRecords.AddRange(rows.Where(r => !existingIds.Contains(r.Id)));
        await db.SaveChangesAsync(ct);
    }

    public async Task ClearMissingBackupFolderAsync(byte[] booksKey, CancellationToken ct = default)
    {
        await using var db = OpenLiveWithKey(booksKey);
        var book = await db.BookSettings.FirstOrDefaultAsync(ct);
        if (book is not null
            && !string.IsNullOrWhiteSpace(book.BackupFolder)
            && !Directory.Exists(book.BackupFolder))
        {
            // The restored books came from another computer; don't carry over its drive letter.
            book.BackupFolder = string.Empty;
            await db.SaveChangesAsync(ct);
        }
    }

    private SqliteOfflineCPADbContext OpenStaged(string stagedRoot, byte[] booksKey)
    {
        var dbPath = Path.Combine(stagedRoot, BackupEntries.Database);
        return OpenWithStaticKey(dbPath, booksKey);
    }

    private SqliteOfflineCPADbContext OpenLiveWithKey(byte[] booksKey) => OpenWithStaticKey(paths.DatabaseFile, booksKey);

    private static SqliteOfflineCPADbContext OpenWithStaticKey(string dbPath, byte[] booksKey)
    {
        var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=" + dbPath + ";Pooling=false")
            .AddInterceptors(new SqliteTempStoreInterceptor(new StaticBooksKeyStore(booksKey)))
            .Options;
        return new SqliteOfflineCPADbContext(options);
    }

    private async Task<BackupBooksSummary> ReadAsync(OfflineCPADbContext db, string uploadsFolder, CancellationToken ct)
    {
        var entries = await db.JournalEntries.Include(e => e.Postings).ToListAsync(ct);
        var periods = await db.Periods.OrderBy(p => p.StartDate).ToListAsync(ct);
        var accounts = await db.Accounts.ToListAsync(ct);

        var ledgerEntries = entries.Where(e => e.IsInLedger).ToList();
        var postings = ledgerEntries.SelectMany(e => e.Postings).ToList();
        var totalDebits = postings.Where(p => p.Amount > 0m).Sum(p => p.Amount);
        var totalCredits = postings.Where(p => p.Amount < 0m).Sum(p => -p.Amount);

        var balanceByAccount = postings.GroupBy(p => p.AccountId).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        decimal revenue = 0m, expenses = 0m;
        foreach (var account in accounts)
        {
            if (!balanceByAccount.TryGetValue(account.Id, out var balance))
            {
                continue;
            }

            if (account.Type == AccountType.Revenue)
            {
                revenue += -balance;
            }
            else if (account.Type == AccountType.Expense)
            {
                expenses += balance;
            }
        }

        // Period totals compare by debits moved, not net: balanced entries net to zero, so the net would always match.
        var periodTotals = ledgerEntries
            .GroupBy(e => e.PeriodId)
            .ToDictionary(g => g.Key, g => g.SelectMany(e => e.Postings).Where(p => p.Amount > 0m).Sum(p => p.Amount));
        var periodInfos = periods.Select(p => new PeriodLockInfo(
            p.Name, p.StartDate, p.EndDate, p.IsLocked, p.LockedAtUtc,
            periodTotals.GetValueOrDefault(p.Id), p.Id)).ToList();

        var documents = paths.ListSealedDocumentNames(uploadsFolder);

        var accountBalances = accounts
            .Select(a => new AccountBalanceInfo(a.Code, a.Name, balanceByAccount.GetValueOrDefault(a.Id)))
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .ToList();

        var lastAuditAtUtc = await db.LedgerAuditRecords
            .Select(r => (DateTime?)r.OccurredAtUtc)
            .MaxAsync(ct);

        return new BackupBooksSummary(
            entries.Count,
            entries.Count == 0 ? null : entries.Max(e => e.Date),
            documents.Count,
            periodInfos,
            totalDebits,
            totalCredits,
            revenue - expenses,
            entries.Select(e => e.Id).ToList(),
            documents,
            Trips: await db.MileageLog.CountAsync(ct),
            Expenses: await db.Expenses.CountAsync(e => e.Status != Domain.Enums.ExpenseStatus.Deleted, ct),
            Vendors: await db.Vendors.CountAsync(ct),
            PaymentLinks: await db.VendorPayments.CountAsync(ct),
            PaperRecords: await db.PaperRecords.CountAsync(ct),
            Accounts: accounts.Count,
            LastAuditAtUtc: lastAuditAtUtc,
            AccountBalances: accountBalances,
            EntryDates: entries.Select(e => new EntryDateInfo(e.Id, e.Date)).ToList(),
            PeriodAccounts: ledgerEntries
                .SelectMany(e => e.Postings.Where(p => p.Amount > 0m).Select(p => (e.PeriodId, p.AccountId, p.Amount)))
                .GroupBy(x => (x.PeriodId, x.AccountId))
                .Select(g => new PeriodAccountInfo(g.Key.PeriodId, g.Key.AccountId, g.Sum(x => x.Amount)))
                .ToList());
    }
}
