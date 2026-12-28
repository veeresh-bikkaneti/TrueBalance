using Application.Backups;
using Application.Interfaces;
using Infrastructure.Backups;
using Infrastructure.BooksKeys;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Infrastructure.Options;
using Infrastructure.Vault;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Backups;

/// <summary>
/// One real books setup for backup tests: an encrypted SQLite database, a file
/// books key store, a vault with a fake passphrase, sealed documents, and all
/// backup adapters wired by hand. All data is fake.
/// </summary>
public sealed class BackupHarness : IDisposable
{
    public const string Passphrase = "fake passphrase for tests";
    public const string Passphrase2 = "second fake passphrase for tests";

    public string Root { get; } = Directory.CreateTempSubdirectory("tb-backup-").FullName;
    public string DataFolder => Root;
    public string DatabasePath => Path.Combine(Root, "truebalance.db");
    public string BooksKeyPath => Path.Combine(Root, "truebalance.bookskey");
    public string Uploads { get; }
    public string BackupFolder { get; }
    public string Fingerprint { get; }

    public EncryptedFileVault Vault { get; }
    public FileBooksKeyStore Keys { get; }
    public ServiceProvider Provider { get; }
    public IServiceScope Scope { get; private set; }
    public OfflineCPADbContext Db => Scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
    public BackupPaths Paths { get; }
    public RestoreGate Gate { get; } = new();
    public RestoreSessionStore Sessions { get; }
    public FakeClock Clock { get; } = new(new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc));

    public BackupHarness(bool newComputer = false)
    {
        NewComputer = newComputer;
        Uploads = Directory.CreateDirectory(Path.Combine(Root, "user-assets")).FullName;
        BackupFolder = Root + "-files";
        Directory.CreateDirectory(BackupFolder);
        Fingerprint = Path.Combine(Root, "pii-fingerprint.key");

        Vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = Uploads }));
        Keys = new FileBooksKeyStore(BooksKeyPath, () => Vault);

        var services = new ServiceCollection();
        services.AddEncryptedSqliteStore(DatabasePath, Keys);
        Provider = services.BuildServiceProvider();
        Scope = Provider.CreateScope();

        Paths = new BackupPaths(
            new BooksDatabaseLocation(DatabasePath),
            Options.Create(new UploadOptions { Directory = Uploads }),
            Options.Create(new PiiOptions { FingerprintKeyPath = Fingerprint }));

        Sessions = new RestoreSessionStore(Paths);
        if (!newComputer)
        {
            Keys.GetKey(); // machine copy first, like the real unlock flow: the vault seal comes after the vault exists
            Vault.SetupAsync(Passphrase).GetAwaiter().GetResult();
            Keys.RewrapWithVault();
            File.WriteAllBytes(Fingerprint, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        }
    }

    /// <summary>True for a fresh install with no vault yet (the "new computer" path).</summary>
    public bool NewComputer { get; }

    public EfBooksSummaryStore Summaries => new(Db, Paths, new Infrastructure.TaxMaps.JsonTaxMapCatalog(Path.Combine(AppContext.BaseDirectory, "tax-maps")));
    public EfBookSettingsStore Settings => new(Db);
    public EfLedgerStore Ledger => new(Db);
    public BackupIndexStore Index => new(Paths);
    public IBackupKeys BackupKeys => new BackupKeys(Vault);
    public IFingerprintKeyStore FingerprintKeys => new Infrastructure.Pii.FingerprintKeyStoreAdapter(
        Options.Create(new PiiOptions { FingerprintKeyPath = Fingerprint, ProtectKeyFile = false }), Paths);
    public IBackupSnapshot Snapshot => new SqliteBackupSnapshot(Paths, Keys);
    public IBackupBundleWriter Writer => new BackupBundleWriterImpl();
    public IBackupBundleReader Reader => new BackupBundleReaderImpl();
    public IDataFolderSwap Swap => new DataFolderSwap(Paths);
    public IBooksHostControl HostControl => new BooksHostControl(Db, Vault, Keys, Gate);
    public IPiiMasker Masker => new MaskingPiiMasker();

    public MakeBackup MakeBackup() => new(Paths, BackupKeys, FingerprintKeys, Keys, Snapshot, Writer, Index, Settings, Ledger, Summaries, Clock);
    public ListBackups ListBackups() => new(Paths, Reader, Index, Settings);
    public CheckBackup CheckBackup() => new(Paths, BackupKeys, Reader, Index, Settings, Clock);
    public SetBackupFolder SetFolder() => new(Paths, Settings);
    public GetBackupStatus Status() => new(Paths, Settings, Ledger, Clock);
    public SetBackupReminder SetReminder() => new(Settings, Clock);
    public SnoozeBackupReminder Snooze() => new(Settings, Clock);
    public ReminderIcs Reminder() => new(Settings, Clock);
    public OpenRestore OpenRestore() => new(Paths, BackupKeys, Reader, Summaries, Settings, Ledger, Vault, Sessions, Clock);
    public ConfirmRestore ConfirmRestore() => ConfirmRestore(Masker);

    public ConfirmRestore ConfirmRestore(IPiiMasker masker) => new(Paths, BackupKeys, Summaries, Swap, HostControl, Vault, FingerprintKeys, MakeBackup(), Sessions, masker, Clock);
    public RemovedEntriesCsv RemovedCsv() => new(Summaries, new Infrastructure.Reporting.ReportFileExporter(), Masker, Sessions, Clock);

    /// <summary>Seeds one posted, balanced entry and returns its id. The period and accounts are created once.</summary>
    public async Task<(Guid EntryId, Guid PeriodId)> SeedEntryAsync(decimal amount = 100m, DateOnly? date = null, string memo = "Fake Vendor 1 purchase")
    {
        var period = await Db.Periods.FirstOrDefaultAsync() ?? await SeedPeriodAsync();
        var checking = await EnsureAccountAsync("1000", "Fake Checking", Domain.Enums.AccountType.Asset);
        var expense = await EnsureAccountAsync("5000", "Fake Expense", Domain.Enums.AccountType.Expense);
        var entry = Domain.Entities.JournalEntry.CreateDraft(
            date ?? LedgerTestData.Day, memo, period,
            new[] { Domain.Entities.Posting.Create(expense.Id, amount), Domain.Entities.Posting.Create(checking.Id, -amount) },
            Clock.UtcNow);
        entry.Post(period, Clock.UtcNow);
        Db.JournalEntries.Add(entry);
        await Db.SaveChangesAsync();
        return (entry.Id, period.Id);
    }

    public async Task<Domain.Entities.Period> SeedPeriodAsync(string name = "Fake Period 2026")
    {
        var period = Domain.Entities.Period.Create(name, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Db.Periods.Add(period);
        await Db.SaveChangesAsync();
        return period;
    }

    private async Task<Domain.Entities.Account> EnsureAccountAsync(string code, string name, Domain.Enums.AccountType type)
    {
        var account = await Db.Accounts.FirstOrDefaultAsync(a => a.Code == code);
        if (account is null)
        {
            account = new Domain.Entities.Account { Code = code, Name = name, Type = type };
            Db.Accounts.Add(account);
            await Db.SaveChangesAsync();
        }

        return account;
    }

    public async Task<Guid> SeedDocumentAsync()
    {
        var upload = await Vault.SaveAsync(new MemoryStream(new byte[] { 1, 2, 3, 4 }), 4, "fake statement.pdf", "application/pdf");
        return upload.Id;
    }

    public async Task SetBackupFolderAsync()
    {
        var book = await Settings.GetAsync() ?? new Domain.Entities.BookSettings { Chart = "fake", TaxYear = 2026 };
        book.BackupFolder = BackupFolder;
        await Settings.SaveAsync(book);
    }

    /// <summary>After a restore swapped the data folder, the host rebuilds its scope; tests do the same.</summary>
    public void Reopen()
    {
        Scope.Dispose();
        SqliteConnection.ClearAllPools(); // release the old scope's handles on the swapped files
        Scope = Provider.CreateScope();
    }

    public void Dispose()
    {
        Scope.Dispose();
        Provider.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
        try { Directory.Delete(BackupFolder, recursive: true); } catch (IOException) { }
    }
}
