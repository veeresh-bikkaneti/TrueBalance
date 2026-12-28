using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Backups;
using Application.Charts;
using Application.Interfaces;
using Application.Uploads;
using Backend.Endpoints;
using Domain.Enums;
using Infrastructure.Backups;
using Infrastructure.BooksKeys;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Infrastructure.Options;
using Infrastructure.Pii;
using Infrastructure.Throttle;
using Infrastructure.Vault;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>Fix round 2, through the HTTP endpoints: UNLOCK returns 409 until the exact period
/// names are typed, and while a rollback-incomplete journal exists the vault status reports it and
/// setup (vault and books) is refused. All data is fake.</summary>
[Collection("BackupSwapSeams")] // confirm goes through the same static swap seams as the other restore tests
public sealed class RestoreUnlockEndpointTests : IDisposable
{
    private const string Passphrase = "fake passphrase for tests";
    private const string PeriodName = "Fake Period 2026";

    private readonly string _root = Directory.CreateTempSubdirectory("tb-restore-http-").FullName;
    private readonly string _dbPath;
    private readonly string _uploads;
    private readonly string _fingerprint;
    private readonly string _backupFolder;
    private readonly BackupPaths _paths;
    private readonly EncryptedFileVault _vault;
    private readonly FileBooksKeyStore _keys;
    private readonly FakeClock _clock = new(new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc));

    public RestoreUnlockEndpointTests()
    {
        _dbPath = Path.Combine(_root, "truebalance.db");
        _uploads = Directory.CreateDirectory(Path.Combine(_root, "user-assets")).FullName;
        _fingerprint = Path.Combine(_root, "pii-fingerprint.key");
        _backupFolder = _root + "-files";
        Directory.CreateDirectory(_backupFolder);

        _vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = _uploads }));
        _keys = new FileBooksKeyStore(Path.Combine(_root, "truebalance.bookskey"), () => _vault);
        _keys.GetKey();
        _vault.SetupAsync(Passphrase).GetAwaiter().GetResult();
        _keys.RewrapWithVault();
        File.WriteAllBytes(_fingerprint, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

        var uploadOptions = Options.Create(new UploadOptions { Directory = _uploads });
        var piiOptions = Options.Create(new PiiOptions { FingerprintKeyPath = _fingerprint });
        _paths = new BackupPaths(new BooksDatabaseLocation(_dbPath), uploadOptions, piiOptions);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
        try { Directory.Delete(_backupFolder, recursive: true); } catch (IOException) { }
    }

    private async Task<WebApplication> NewAppAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IClock>(_clock);
        builder.Services.AddSingleton<IVaultControl>(_vault);
        builder.Services.AddSingleton<IBooksKeyStore>(_keys);
        builder.Services.AddSingleton<IWrongTryThrottle>(new WrongTryThrottle(_clock));
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton<IChartOfAccountsSeeder>(new FakeSeeder());
        builder.Services.AddSingleton<IBackupPaths>(_paths);
        builder.Services.AddSingleton<IOptions<UploadOptions>>(Options.Create(new UploadOptions { Directory = _uploads }));
        builder.Services.AddSingleton<IOptions<PiiOptions>>(Options.Create(new PiiOptions { FingerprintKeyPath = _fingerprint }));
        builder.Services.AddEncryptedSqliteStore(_dbPath, _keys);
        builder.Services.AddSingleton<IBackupKeys>(new BackupKeys(_vault));
        builder.Services.AddSingleton<IBackupSnapshot>(new SqliteBackupSnapshot(_paths, _keys));
        builder.Services.AddSingleton<IBackupBundleWriter>(new BackupBundleWriterImpl());
        builder.Services.AddSingleton<IBackupBundleReader>(new BackupBundleReaderImpl());
        builder.Services.AddSingleton<IBackupIndexStore>(new BackupIndexStore(_paths));
        builder.Services.AddSingleton<IDataFolderSwap>(new DataFolderSwap(_paths));
        builder.Services.AddSingleton<RestoreGate>();
        builder.Services.AddSingleton<IFingerprintKeyStore>(new FingerprintKeyStoreAdapter(
            Options.Create(new PiiOptions { FingerprintKeyPath = _fingerprint }), _paths));
        builder.Services.AddSingleton<RestoreSessionStore>();
        builder.Services.AddScoped<ILedgerStore>(sp => new EfLedgerStore(sp.GetRequiredService<OfflineCPADbContext>()));
        builder.Services.AddScoped<IBookSettingsStore>(sp => new EfBookSettingsStore(sp.GetRequiredService<OfflineCPADbContext>()));
        builder.Services.AddScoped<IBooksSummaryStore>(sp => new EfBooksSummaryStore(sp.GetRequiredService<OfflineCPADbContext>(), _paths,
            new Infrastructure.TaxMaps.JsonTaxMapCatalog(Path.Combine(AppContext.BaseDirectory, "tax-maps"))));
        builder.Services.AddScoped<IBooksHostControl>(sp => new BooksHostControl(
            sp.GetRequiredService<OfflineCPADbContext>(), _vault, _keys, sp.GetRequiredService<RestoreGate>()));
        new BackupEndpoints().AddServices(builder.Services);
        new VaultEndpoints().AddServices(builder.Services);
        builder.Services.AddScoped<GetBookSettings>();

        await using var seed = builder.Services.BuildServiceProvider().CreateAsyncScope();
        var db = seed.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        var period = Domain.Entities.Period.Create(PeriodName, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        db.Periods.Add(period);
        var checking = new Domain.Entities.Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var expense = new Domain.Entities.Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense };
        db.Accounts.AddRange(checking, expense);
        var entry = Domain.Entities.JournalEntry.CreateDraft(
            new DateOnly(2026, 11, 10), "Fake Vendor 1 purchase", period,
            new[] { Domain.Entities.Posting.Create(expense.Id, 100m), Domain.Entities.Posting.Create(checking.Id, -100m) },
            _clock.UtcNow);
        entry.Post(period, _clock.UtcNow);
        db.JournalEntries.Add(entry);
        var book = new Domain.Entities.BookSettings { Chart = "fake", TaxYear = 2026, BackupFolder = _backupFolder };
        db.BookSettings.Add(book);
        await db.SaveChangesAsync();

        var app = builder.Build();
        new BackupEndpoints().Map(app);
        new VaultEndpoints().Map(app);
        new BookEndpoints().Map(app);
        await app.StartAsync();
        return app;
    }

    private void WriteIncompleteJournal()
    {
        Directory.CreateDirectory(_paths.StagingRoot);
        var staging = Path.Combine(_paths.StagingRoot, "restore-fake");
        File.WriteAllText(Path.Combine(_paths.StagingRoot, "swap.json"), JsonSerializer.Serialize(new
        {
            StagingDir = staging,
            OldDir = Path.Combine(staging, "old"),
            Phase = "rollback-incomplete",
            Moved = new[] { "F|x|y" },
            Completed = false,
        }));
    }

    [Fact]
    public async Task Unlock_returns_409_until_the_exact_period_names_are_typed_and_a_rollback_incomplete_journal_refuses_setup()
    {
        await using var app = await NewAppAsync();
        var client = app.GetTestClient();

        // While a rollback-incomplete journal exists: status reports it, setup and unlock are refused.
        WriteIncompleteJournal();
        var status = await client.GetFromJsonAsync<JsonElement>("/api/vault/status");
        Assert.True(status.GetProperty("rollbackIncomplete").GetBoolean());
        var vaultSetup = await client.PostAsJsonAsync("/api/vault/setup", new { passphrase = Passphrase });
        Assert.Equal(HttpStatusCode.BadRequest, vaultSetup.StatusCode);
        Assert.Equal(BackupMessages.RollbackIncomplete, (await vaultSetup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        var vaultUnlock = await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Passphrase });
        Assert.Equal(HttpStatusCode.BadRequest, vaultUnlock.StatusCode);
        Assert.Equal(BackupMessages.RollbackIncomplete, (await vaultUnlock.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        var restoreOpen = await client.PostAsJsonAsync("/api/backups/restore/open",
            new { fileName = "whatever.tbbackup", secret = Passphrase, recovery = false });
        Assert.Equal(HttpStatusCode.BadRequest, restoreOpen.StatusCode);
        Assert.Equal(BackupMessages.RollbackIncomplete, (await restoreOpen.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        var booksSetup = await client.PostAsJsonAsync("/api/books/setup", new { kind = "fake" });
        Assert.Equal(HttpStatusCode.BadRequest, booksSetup.StatusCode);
        Assert.Equal(BackupMessages.RollbackIncomplete, (await booksSetup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        File.Delete(Path.Combine(_paths.StagingRoot, "swap.json"));
        status = await client.GetFromJsonAsync<JsonElement>("/api/vault/status");
        Assert.False(status.GetProperty("rollbackIncomplete").GetBoolean());

        // Make a backup, then lock the period after it.
        var made = await client.PostAsync("/api/backups", null);
        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        var fileName = (await made.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("fileName").GetString()!;

        Guid periodId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            var period = await db.Periods.SingleAsync();
            periodId = period.Id;
            var lockedAt = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            period.Lock(lockedAt);
            db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
                LedgerAction.PeriodLocked, "PeriodLocked", "local", lockedAt, periodId: period.Id));
            await db.SaveChangesAsync();
        }

        var opened = await client.PostAsJsonAsync("/api/backups/restore/open",
            new { fileName, secret = Passphrase, recovery = false });
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        var restoreId = (await opened.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("restoreId").GetString()!;

        // Confirm with RESTORE but no UNLOCK: 409, nothing changes.
        var refused = await client.PostAsJsonAsync($"/api/backups/restore/{restoreId}/confirm",
            new { confirmation = "RESTORE", unlockConfirmation = (string?)null, reason = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(BackupMessages.TypeUnlock, (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            Assert.True((await db.Periods.SingleAsync()).IsLocked);
            Assert.Single(await db.JournalEntries.ToListAsync());
            Assert.Empty(await db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.BackupRestored).ToListAsync());
        }

        // A wrong period name: still 409.
        var wrong = await client.PostAsJsonAsync($"/api/backups/restore/{restoreId}/confirm",
            new { confirmation = "RESTORE", unlockConfirmation = "UNLOCK Wrong Name", reason = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);

        // The exact text: 200, the period is reopened, the restore row names it.
        var done = await client.PostAsJsonAsync($"/api/backups/restore/{restoreId}/confirm",
            new { confirmation = "RESTORE", unlockConfirmation = $"UNLOCK {PeriodName}", reason = (string?)null });
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        var result = await done.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("reopenedLockedPeriods").GetBoolean());

        // The confirm locked the books; open them again with the backup's passphrase to verify.
        await _vault.UnlockAsync(Passphrase);
        _keys.RewrapWithVault();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
            Assert.False((await db.Periods.SingleAsync()).IsLocked);
            var restoredRow = await db.LedgerAuditRecords.SingleAsync(r => r.Action == LedgerAction.BackupRestored);
            Assert.Contains($"Reopened: {PeriodName}", restoredRow.Details, StringComparison.Ordinal);
        }
    }

    private sealed class FakeSeeder : IChartOfAccountsSeeder
    {
        public IReadOnlyList<string> SupportedKinds { get; } = new[] { "fake" };

        public Task<ChartSeedFile> LoadAsync(string kind, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> SeedAsync(string kind, int? taxYear = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }
}
