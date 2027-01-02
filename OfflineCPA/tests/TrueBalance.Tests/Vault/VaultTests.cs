using Infrastructure;
using System.Text;
using Application.Imports;
using Application.Interfaces;
using Application.Uploads;
using Backend.Services;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Infrastructure.Options;
using Infrastructure.Papers.Readers;
using Infrastructure.Papers.Templates;
using Infrastructure.Services;
using Infrastructure.Vault;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Vault;

public sealed class VaultTests : IDisposable
{
    private const string Passphrase = "fake passphrase for tests";
    private const string Locked = "Unlock the books first.";

    private static readonly string Csv = "date,description,amount,balance\n" +
        $"2026-06-15,Fake Payer {FakePii.SsnFormatted} acct {FakePii.AccountNumberA},10.00,10.00\n" +
        $"2026-06-16,Fake Vendor card {FakePii.CardNumberSpaced},-4.00,6.00\n";

    private readonly string _root = Directory.CreateTempSubdirectory("tb-vault-").FullName;
    private string Uploads => Path.Combine(_root, "uploads");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private EncryptedFileVault NewVault() =>
        new(Microsoft.Extensions.Options.Options.Create(new UploadOptions { Directory = Uploads }));

    private async Task<EncryptedFileVault> UnlockedVaultAsync()
    {
        var vault = NewVault();
        await vault.UnlockAsync(Passphrase);
        return vault;
    }

    private static Task<StoredUpload> SaveAsync(IDocumentVault vault, string text) =>
        vault.SaveAsync(new MemoryStream(Encoding.UTF8.GetBytes(text)), Encoding.UTF8.GetByteCount(text), "statement.csv", "text/csv");

    private static async Task<string?> ReadAsync(IDocumentVault vault, StoredUpload stored)
    {
        await using var stream = await vault.OpenReadAsync(stored.Id, stored.Extension);
        return stream is null ? null : await new StreamReader(stream).ReadToEndAsync();
    }

    private void AssertNoPlainContent(string directory)
    {
        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(file));
            foreach (var raw in FakePii.AllRaw.Append("Fake Payer").Append("Fake Vendor"))
                Assert.False(text.Contains(raw, StringComparison.Ordinal), $"{Path.GetFileName(file)} holds plain text.");
        }
    }

    [Fact]
    public async Task A_stored_document_reads_back_after_a_new_unlock_and_stays_encrypted_on_disk()
    {
        var stored = await SaveAsync(await UnlockedVaultAsync(), Csv);

        Assert.Equal(Csv, await ReadAsync(await UnlockedVaultAsync(), stored));
        AssertNoPlainContent(Uploads);
    }

    [Fact]
    public async Task A_wrong_passphrase_fails_closed()
    {
        await UnlockedVaultAsync();
        var vault = NewVault();

        await Assert.ThrowsAsync<VaultException>(() => vault.UnlockAsync("another fake passphrase"));

        Assert.False(vault.IsUnlocked);
    }

    [Fact]
    public async Task A_short_passphrase_cannot_create_a_vault()
    {
        var vault = NewVault();

        await Assert.ThrowsAsync<VaultException>(() => vault.UnlockAsync("short"));

        Assert.False(vault.IsUnlocked);
        Assert.False(File.Exists(Path.Combine(Uploads, "vault.json")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData(null)]
    public async Task Damaged_or_missing_settings_never_start_a_new_vault_over_stored_files(string? settings)
    {
        await SaveAsync(await UnlockedVaultAsync(), Csv);
        var path = Path.Combine(Uploads, "vault.json");
        if (settings is null) File.Delete(path);
        else File.WriteAllText(path, settings);
        var vault = NewVault();

        await Assert.ThrowsAsync<VaultException>(() => vault.UnlockAsync(Passphrase));

        Assert.False(vault.IsUnlocked);
    }

    [Fact]
    public async Task A_tampered_or_renamed_file_fails_to_decrypt()
    {
        var vault = await UnlockedVaultAsync();
        var first = await SaveAsync(vault, Csv);
        var second = await SaveAsync(vault, Csv);

        File.Copy(first.FullPath, second.FullPath, overwrite: true);
        await Assert.ThrowsAsync<VaultException>(() => vault.OpenReadAsync(second.Id, second.Extension));

        var bytes = File.ReadAllBytes(first.FullPath);
        bytes[^1] ^= 1;
        File.WriteAllBytes(first.FullPath, bytes);
        await Assert.ThrowsAsync<VaultException>(() => vault.OpenReadAsync(first.Id, first.Extension));
    }

    [Fact]
    public async Task A_locked_vault_refuses_upload_import_preview_and_purge()
    {
        var vault = NewVault();
        using var db = NewDb(Guid.NewGuid().ToString());
        var store = new EfImportStore(db);
        var batchId = await new QueueImport(store, new SystemClock()).HandleAsync(Guid.NewGuid(), ".csv");
        var account = LedgerTestData.Checking();
        db.Add(account);
        db.SaveChanges();
        var importers = new IStatementImporter[] { new ReaderStatementImporter(new CsvPaperReader(), ".csv") };

        var refusals = new[]
        {
            await Record.ExceptionAsync(() => SaveAsync(vault, Csv)),
            await Record.ExceptionAsync(() => vault.OpenReadAsync(Guid.NewGuid(), ".csv")),
            await Record.ExceptionAsync(() => new ImportStatement(store, vault, importers, new MaskingPiiMasker())
                .HandleAsync(new ImportStatementCommand(batchId, account.Id, "Fake Bank 1", new ConfirmedLayout(AmountLayout.Signed)))),
            await Record.ExceptionAsync(() => new PreviewCsvLayout(store, vault, importers, new MaskingPiiMasker()).HandleAsync(batchId, null)),
            await Record.ExceptionAsync(() => vault.PurgeOriginalsAsync(new[] { Guid.NewGuid() }))
        };

        Assert.All(refusals, e => Assert.Equal(Locked, Assert.IsType<VaultLockedException>(e).Message));
        Assert.Equal(ImportBatchStatus.Queued, Assert.Single(db.ImportBatches).Status);
        Assert.Empty(db.PaperTemplates);
    }

    [Fact]
    public async Task A_purge_takes_one_locked_year_and_leaves_the_other_alone()
    {
        // BG-010: the purge names a year, and only a locked year is offered, so a cleanup of last
        // year's statements cannot take this year's originals with it.
        var vault = await UnlockedVaultAsync();
        var lastYear = await SaveAsync(vault, Csv);
        var thisYear = await SaveAsync(vault, Csv);
        var database = Guid.NewGuid().ToString();
        using var db = NewDb(database);
        var period2025 = Period.Create("Fake Period 2025", new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31));
        var period2026 = LedgerTestData.YearPeriod();
        period2025.Lock(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        period2026.Lock(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
        db.AddRange(LedgerTestData.Checking(), period2025, period2026);
        db.AddRange(
            new PaperRecord { Id = lastYear.Id, FileName = "fake-2025.csv", Format = PaperFormat.Csv,
                Status = "Needs you", CreatedUtc = new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc) },
            new PaperRecord { Id = thisYear.Id, FileName = "fake-2026.csv", Format = PaperFormat.Csv,
                Status = "Needs you", CreatedUtc = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc) });
        db.SaveChanges();

        var purge = new PurgeOriginals(vault, new Application.Ledger.GetLockedYears(new EfLedgerStore(db)),
            new EfPaperStore(db), new EfImportStore(db), new EfExpenseStore(db));

        var offered = await purge.HandleAsync(year: null, confirm: false);
        Assert.Equal(new[] { 2025, 2026 }, offered.LockedYears);
        Assert.Equal(2025, offered.Year);
        Assert.Equal(1, offered.Count);
        Assert.Empty(offered.Refused!);

        var done = await purge.HandleAsync(year: 2025, confirm: true);
        Assert.Equal((true, 1, 2025), (done.Purged, done.Deleted, done.Year!.Value));
        Assert.Null(await ReadAsync(vault, lastYear));
        Assert.NotNull(await ReadAsync(vault, thisYear));

        // A year that is not locked is refused by name, not silently skipped.
        var refused = await Record.ExceptionAsync(() => purge.HandleAsync(year: 2024, confirm: true));
        Assert.Equal(PurgeOriginals.YearNotLocked, Assert.IsType<LedgerRuleException>(refused).Message);
    }

    [Fact]
    public async Task A_kept_receipt_keeps_the_original_it_is_kept_on()
    {
        // BG-010: the file a kept receipt points at is the evidence behind an expense, so the purge
        // lists it and leaves it alone.
        var vault = await UnlockedVaultAsync();
        var receipt = await SaveAsync(vault, Csv);
        var database = Guid.NewGuid().ToString();
        using var db = NewDb(database);
        var period = LedgerTestData.YearPeriod();
        period.Lock(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
        db.AddRange(LedgerTestData.Checking(), period);
        db.Add(new PaperRecord { Id = receipt.Id, FileName = "fake-receipt.csv", Format = PaperFormat.Csv,
            Status = "Ready", CreatedUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) });
        db.SaveChanges();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 3, 2), "fake vendor", 12.34m,
            "fake purpose", PaidWith.Cash, true, null, new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc));
        expense.AttachReceipt(receipt.Id);
        db.Add(expense);
        db.SaveChanges();

        var purge = new PurgeOriginals(vault, new Application.Ledger.GetLockedYears(new EfLedgerStore(db)),
            new EfPaperStore(db), new EfImportStore(db), new EfExpenseStore(db));
        var plan = await purge.HandleAsync(year: 2026, confirm: false);

        Assert.Equal(0, plan.Count);
        var refusal = Assert.Single(plan.Refused!);
        Assert.Equal(receipt.Id, refusal.DocumentId);
        Assert.Equal("fake-receipt.csv", refusal.FileName);
        Assert.Contains("kept receipt", refusal.Reason);
        Assert.True(File.Exists(receipt.FullPath));
    }

    [Fact]
    public async Task Folder_intake_waits_while_locked_then_leaves_no_plain_copy()
    {
        var input = Directory.CreateDirectory(Path.Combine(_root, "input")).FullName;
        var dropped = Path.Combine(input, "statement.csv");
        await File.WriteAllTextAsync(dropped, Csv);
        var vault = NewVault();
        var database = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        // The real adapters, as the app has them: the watcher asks intake whether a file is a tax form.
        // The test's own vault and database are registered after, so they win.
        services.AddOptions();
        services.AddInfrastructureAdapterModules();
        services.AddDbContext<OfflineCPADbContext>(o => o.UseInMemoryDatabase(database));
        services.AddSingleton<IDocumentVault>(vault);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<QueueImport>();
        services.AddScoped<Application.Papers.IngestPapers>();
        using var provider = services.BuildServiceProvider();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Bookkeeping:InputDirectory"] = input }).Build();
        var watcher = new LocalFileProcessorService(NullLogger<LocalFileProcessorService>.Instance, config, provider);

        await watcher.ProcessFilesAsync(CancellationToken.None);
        Assert.True(File.Exists(dropped));
        Assert.Empty(NewDb(database).ImportBatches);

        await vault.UnlockAsync(Passphrase);
        await watcher.ProcessFilesAsync(CancellationToken.None);

        Assert.Single(NewDb(database).ImportBatches);
        Assert.Empty(Directory.GetFiles(input, "*", SearchOption.AllDirectories));
        AssertNoPlainContent(Uploads);
    }

    [Fact]
    public async Task Import_reads_the_decrypted_stream_and_purge_leaves_ledger_and_rows_alone()
    {
        var vault = await UnlockedVaultAsync();
        var stored = await SaveAsync(vault, Csv);
        var database = Guid.NewGuid().ToString();
        using var db = NewDb(database);
        var account = LedgerTestData.Checking();
        db.AddRange(account, LedgerTestData.YearPeriod());
        db.SaveChanges();
        var store = new EfImportStore(db);
        var batchId = await new QueueImport(store, new SystemClock()).HandleAsync(stored.Id, stored.Extension);

        var count = await new ImportStatement(store, vault, new IStatementImporter[] { new ReaderStatementImporter(new CsvPaperReader(), ".csv") }, new MaskingPiiMasker())
            .HandleAsync(new ImportStatementCommand(batchId, account.Id, "Fake Bank 1", new ConfirmedLayout(AmountLayout.Signed)));

        Assert.Equal(2, count);
        AssertNoPlainContent(Uploads);

        // BG-010: a statement whose lines are still waiting in Sort and post keeps its original,
        // and the purge says so instead of quietly taking the evidence.
        var period = await db.Periods.SingleAsync();
        period.Lock(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
        db.SaveChanges();

        var purge = new PurgeOriginals(vault, new Application.Ledger.GetLockedYears(new EfLedgerStore(db)),
            new EfPaperStore(db), store, new EfExpenseStore(db));
        Assert.Equal(new[] { 2026 }, (await purge.HandleAsync(year: null, confirm: false)).LockedYears);

        var refused = await purge.HandleAsync(year: 2026, confirm: false);
        Assert.False(refused.Purged);
        Assert.Equal(0, refused.Count);
        var refusal = Assert.Single(refused.Refused!);
        Assert.Equal(stored.Id, refusal.DocumentId);
        Assert.Contains("still waiting", refusal.Reason);
        Assert.True(File.Exists(stored.FullPath));
        Assert.Contains("irs.gov", refused.Warning);

        // Once the lines are dealt with, the same year's purge takes the original and leaves the books.
        db.StagedRows.ToList().ForEach(row => row.Discard());
        db.SaveChanges();

        var plan = await purge.HandleAsync(year: 2026, confirm: false);
        Assert.Equal(1, plan.Count);

        var done = await purge.HandleAsync(year: 2026, confirm: true);
        Assert.Equal((true, 1), (done.Purged, done.Deleted));
        Assert.Null(await ReadAsync(vault, stored));
        Assert.True(File.Exists(Path.Combine(Uploads, "vault.json")));
        Assert.Equal(2, db.StagedRows.Count());
        Assert.Single(db.Accounts);
        Assert.Single(db.ImportBatches);
    }

    [Fact]
    public async Task Existing_plain_uploads_are_encrypted_once_and_running_again_changes_nothing()
    {
        Directory.CreateDirectory(Uploads);
        var id = Guid.NewGuid();
        var plain = Path.Combine(Uploads, id.ToString("N") + ".csv");
        await File.WriteAllTextAsync(plain, Csv);
        var vault = NewVault();

        Assert.Equal(1, await vault.UnlockAsync(Passphrase));
        Assert.Equal(0, await vault.UnlockAsync(Passphrase));

        Assert.False(File.Exists(plain));
        await using var stream = await vault.OpenReadAsync(id, ".csv");
        Assert.Equal(Csv, await new StreamReader(stream!).ReadToEndAsync());
        AssertNoPlainContent(Uploads);
        Assert.Equal(2, Directory.GetFiles(Uploads).Length); // settings and one encrypted file
    }

    /// <summary>
    /// BG-228 full scenario: three unimportable papers are left out with a reason, the year is
    /// locked, and the purge deletes the unlinked originals while refusing the one a kept receipt
    /// links to. Proves the whole chain: leave-out → lock → purge with receipt protection.
    /// </summary>
    [Fact]
    public async Task BG228_leave_out_then_lock_then_purge_refuses_the_linked_receipt()
    {
        var vault = await UnlockedVaultAsync();
        var paper1 = await SaveAsync(vault, Csv);
        var paper2 = await SaveAsync(vault, Csv);
        var paper3 = await SaveAsync(vault, Csv);
        var database = Guid.NewGuid().ToString();
        using var db = NewDb(database);

        var period = LedgerTestData.YearPeriod(); // 2026
        period.Lock(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
        db.AddRange(LedgerTestData.Checking(), period);

        // Three papers from 2026, all left out of the books on purpose with a reason (BG-228).
        foreach (var (id, name) in new[] { (paper1.Id, "fake-a.csv"), (paper2.Id, "fake-b.csv"), (paper3.Id, "fake-c.csv") })
            db.Add(new PaperRecord
            {
                Id = id, FileName = name, Format = PaperFormat.Csv, Status = "Left out",
                LeftOutOnPurpose = true, LeftOutReason = "Duplicate of another file",
                CreatedUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            });

        // A kept receipt links paper1 to an expense, so the purge must refuse to delete it.
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 3, 2), "fake vendor", 12.34m,
            "fake purpose", PaidWith.Cash, true, null, new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc));
        expense.AttachReceipt(paper1.Id);
        db.Add(expense);
        db.SaveChanges();

        var purge = new PurgeOriginals(vault, new Application.Ledger.GetLockedYears(new EfLedgerStore(db)),
            new EfPaperStore(db), new EfImportStore(db), new EfExpenseStore(db));

        // Preview: 2 would be deleted, 1 is refused because a kept receipt links to it.
        var plan = await purge.HandleAsync(year: 2026, confirm: false);
        Assert.Equal(2, plan.Count);
        var refusal = Assert.Single(plan.Refused!);
        Assert.Equal(paper1.Id, refusal.DocumentId);
        Assert.Contains("kept receipt", refusal.Reason);

        // Confirm: the two unlinked originals are deleted, the linked one survives.
        var done = await purge.HandleAsync(year: 2026, confirm: true);
        Assert.True(done.Purged);
        Assert.Equal(2, done.Deleted);
        Assert.Null(await ReadAsync(vault, paper2));
        Assert.Null(await ReadAsync(vault, paper3));
        Assert.NotNull(await ReadAsync(vault, paper1));
    }

    private static OfflineCPADbContext NewDb(string name) =>
        new(new DbContextOptionsBuilder<OfflineCPADbContext>().UseInMemoryDatabase(name).Options);
}
