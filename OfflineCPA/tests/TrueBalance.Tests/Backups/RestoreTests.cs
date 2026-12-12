using System.Security.Cryptography;
using System.Text;
using Application.Backups;
using Domain.Enums;
using Infrastructure.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>Restore: open, compare, confirm with safety copy and roll back, lock, audit, schema handling.</summary>
[Collection("BackupSwapSeams")] // shares the static swap seams; running beside the tests that set them fails confirm
public class RestoreTests
{
    [Fact]
    public async Task Full_round_trip_restores_identical_books_then_locks()
    {
        using var h = new BackupHarness();
        var (e1, periodId) = await h.SeedEntryAsync(150m, memo: "first fake entry");
        var (e2, _) = await h.SeedEntryAsync(25m, date: new DateOnly(2026, 7, 1), memo: "second fake entry");
        await h.SeedDocumentAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        // The books move on after the backup: a third entry, a second document, a locked period.
        var (e3, _) = await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20), memo: "=formula fake memo");
        await h.SeedDocumentAsync();
        var period = await h.Db.Periods.FirstAsync();
        period.Lock(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), periodId: periodId));
        await h.Db.SaveChangesAsync();

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        Assert.Equal(2, opened.Backup.Entries);
        Assert.Equal(3, opened.Current.Entries);
        Assert.Equal(1, opened.Compare.RemovedEntries);
        Assert.Equal(1, opened.Compare.RemovedDocuments);
        var locked = Assert.Single(opened.Compare.Periods.Where(p => p.LockedInCurrent && !p.LockedInBackup));
        Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), locked.LockedAtUtc);
        Assert.False(locked.TotalsSame);
        // Both trial balances are in the compare summaries.
        Assert.Equal(175m, opened.Backup.TotalDebits);
        Assert.Equal(1174m, opened.Current.TotalDebits);

        // Confirm is refused without the typed RESTORE.
        await Assert.ThrowsAsync<BackupException>(() =>
            h.ConfirmRestore().HandleAsync(opened.RestoreId, "restore", null, "because fake"));
        await Assert.ThrowsAsync<BackupException>(() =>
            h.ConfirmRestore().HandleAsync(opened.RestoreId, "", null, null));

        // The restore would reopen the period locked after the backup: RESTORE alone is a 409 conflict.
        Assert.True(opened.Compare.TouchesLockedPeriods);
        Assert.Equal(new[] { period.Name }, opened.Compare.LockedPeriodsToReopen);
        var conflict = await Assert.ThrowsAsync<BackupConflictException>(() =>
            h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null));
        Assert.Equal(BackupMessages.TypeUnlock, conflict.Message);
        await Assert.ThrowsAsync<BackupConflictException>(() =>
            h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", "UNLOCK Wrong period", null));

        // The removed-entries CSV holds exactly the entry the restore removes, formula-safe and masked.
        var csv = Encoding.UTF8.GetString(await h.RemovedCsv().HandleAsync(opened.RestoreId));
        Assert.Contains(e3.ToString(), csv);
        Assert.DoesNotContain(e1.ToString(), csv);
        Assert.DoesNotContain(e2.ToString(), csv);
        Assert.Contains("'=formula", csv); // formula-safe cell

        var done = await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", $"UNLOCK {period.Name}", "fake reason with 123-45-6789");
        Assert.Equal(175m, done.RestoredTotalDebits);
        Assert.True(done.ReopenedLockedPeriods);
        Assert.Equal(new[] { period.Name }, done.ReopenedPeriodNames);
        Assert.True(File.Exists(Path.Combine(h.Paths.SafetyCopiesFolder, done.SafetyCopyFileName)));

        // The books are locked now and open with the backup's passphrase.
        Assert.False(h.Vault.IsUnlocked);
        Assert.Null(h.Keys.GetKey());
        Assert.Throws<Application.Uploads.VaultLockedException>(() =>
        {
            using var scope = h.Provider.CreateScope();
            _ = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
        });

        await h.Vault.UnlockAsync(BackupHarness.Passphrase);
        Assert.NotNull(h.Keys.GetKey());
    }

    [Fact]
    public async Task After_restore_the_books_match_the_backup_and_the_audit_record_is_in_them()
    {
        using var h = new BackupHarness();
        var (e1, periodId) = await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var (e3, _) = await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var done = await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, "fake reason with 123-45-6789");

        // Unlock with the backup's passphrase and read the restored books (the host rebuilt its scope during the swap).
        h.Reopen();
        await h.Vault.UnlockAsync(BackupHarness.Passphrase);
        using var scope = h.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
        var entries = await db.JournalEntries.ToListAsync();
        Assert.Single(entries);
        Assert.Equal(e1, entries[0].Id);
        var audit = await db.LedgerAuditRecords.Where(a => a.Action == LedgerAction.BackupRestored).ToListAsync();
        var row = Assert.Single(audit);
        Assert.Equal("BackupRestored", row.EventType);
        Assert.DoesNotContain("123-45-6789", row.Details); // masked
        Assert.DoesNotContain(h.DataFolder, row.Details, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(made.FileName, row.Details, StringComparison.OrdinalIgnoreCase);

        // The safety copy is listed as a safety copy.
        var listed = await h.ListBackups().HandleAsync();
        Assert.Contains(listed, b => b.IsSafetyCopy && b.CheckStatus == "Checked");
    }

    [Fact]
    public async Task A_failed_final_check_rolls_back_and_leaves_the_books_byte_identical()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;

        // Corrupt the staged database so the final check fails after the swap.
        var stagedDb = Path.Combine(session.StagingDir, "truebalance.db");
        var stagedBytes = await File.ReadAllBytesAsync(stagedDb);
        stagedBytes[100] ^= 0xFF;
        await File.WriteAllBytesAsync(stagedDb, stagedBytes);

        h.Reopen(); // release the live database handle so the raw bytes can be read; the host rebuilds its scope the same way
        var dbHashBefore = SHA256.HashData(await File.ReadAllBytesAsync(h.DatabasePath));
        var uploadsBefore = Directory.GetFiles(h.Uploads).Select(f => (Path.GetFileName(f), SHA256.HashData(File.ReadAllBytes(f)))).OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();

        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null));
        Assert.Equal(BackupMessages.NothingRestored, ex.Message);

        h.Reopen(); // the host rebuilds its database scope after the swap attempt
        Assert.Equal(dbHashBefore, SHA256.HashData(await File.ReadAllBytesAsync(h.DatabasePath)));
        var uploadsAfter = Directory.GetFiles(h.Uploads).Select(f => (Path.GetFileName(f), SHA256.HashData(File.ReadAllBytes(f)))).OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();
        Assert.Equal(uploadsBefore.Select(u => u.Item1), uploadsAfter.Select(u => u.Item1));
        foreach (var (name, hash) in uploadsBefore)
        {
            Assert.True(uploadsAfter.Any(u => u.Item1 == name && u.Item2.SequenceEqual(hash)), $"upload {name} changed");
        }

        // The safety copy was still written and is listed.
        var listed = await h.ListBackups().HandleAsync();
        Assert.Contains(listed, b => b.IsSafetyCopy);

        // The books still open with the current passphrase.
        Assert.True(h.Vault.IsUnlocked);
        Assert.NotNull(h.Keys.GetKey());
    }

    [Fact]
    public async Task Too_little_free_space_refuses_before_anything_is_written()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);

        var starved = new StarvedPaths(h.Paths);
        var confirm = new ConfirmRestore(starved, h.BackupKeys, h.Summaries, h.Swap, h.HostControl, h.Vault, h.FingerprintKeys, h.MakeBackup(), h.Sessions, h.Masker, h.Clock);
        var ex = await Assert.ThrowsAsync<BackupException>(() => confirm.HandleAsync(opened.RestoreId, "RESTORE", null, null));
        Assert.StartsWith("Not enough free space for the safety copy.", ex.Message);
        Assert.Contains("Nothing was changed.", ex.Message);
        // Nothing was restored: the live books still have both entries.
        Assert.Equal(2, (await h.Summaries.ReadLiveSummaryAsync()).Entries);
    }

    [Fact]
    public async Task An_older_schema_backup_is_brought_up_to_date_on_the_staged_copy_and_a_newer_one_is_refused()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();

        // Build a bundle whose database is at the migration before Release2, sealed with the same books key.
        var oldDbPath = Path.Combine(h.Root, "old.db");
        var oldKey = h.Keys.GetKey()!;
        var oldContextOptions = new DbContextOptionsBuilder<Infrastructure.Data.Sqlite.SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=" + oldDbPath + ";Pooling=False")
            .AddInterceptors(new Infrastructure.Data.Sqlite.SqliteTempStoreInterceptor(new StaticBooksKeyStore(oldKey)))
            .Options;
        using (var oldDb = new Infrastructure.Data.Sqlite.SqliteOfflineCPADbContext(oldContextOptions))
        {
            oldDb.Database.GetInfrastructure().GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>()
                .Migrate("20261203023147_PaperTemplates");
        }

        var oldSeal = h.Vault.SealWithVaultKey(oldKey);
        File.WriteAllBytes(Path.Combine(h.Root, "old.bookskey.vault"), oldSeal);
        var entries = new List<BackupEntrySource>
        {
            new(BackupEntries.Database, oldDbPath),
            new(BackupEntries.BooksKeySeal, Path.Combine(h.Root, "old.bookskey.vault")),
            new(BackupEntries.FingerprintKey, h.Fingerprint),
            new(BackupEntries.VaultSettings, h.Paths.VaultSettingsFile),
        };
        await h.Writer.WriteAndVerifyAsync(
            h.BackupFolder, "TrueBalance-2026-11-01-0800.tbbackup", entries,
            "20261203023147_PaperTemplates", new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc),
            "1.9.0", await File.ReadAllBytesAsync(h.Paths.VaultSettingsFile), h.Vault.CurrentDataKey());

        var opened = await h.OpenRestore().HandleAsync("TrueBalance-2026-11-01-0800.tbbackup", BackupHarness.Passphrase, recovery: false);
        Assert.True(opened.BroughtUpToDate);
        Assert.Equal("1.9.0", opened.BackupAppVersion);

        // A schema this app does not know is refused with the newer-version message.
        await h.Writer.WriteAndVerifyAsync(
            h.BackupFolder, "TrueBalance-2026-11-02-0800.tbbackup", entries,
            "29991231235959_Future", new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc),
            "9.9.9", await File.ReadAllBytesAsync(h.Paths.VaultSettingsFile), h.Vault.CurrentDataKey());
        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            h.OpenRestore().HandleAsync("TrueBalance-2026-11-02-0800.tbbackup", BackupHarness.Passphrase, recovery: false));
        Assert.Equal(BackupMessages.NewerVersion, ex.Message);
    }

    [Fact]
    public async Task The_second_copy_tip_shows_only_on_the_same_volume_and_hides_after_got_it()
    {
        using var h = new BackupHarness();
        await h.SetBackupFolderAsync();
        // The test backup folder is a sibling of the data folder on the same volume.
        var status = await h.Status().HandleAsync();
        Assert.True(status.SameVolumeAsBooks);
        Assert.False(status.TipDismissed);

        await new DismissSecondCopyTip(h.Settings).HandleAsync(h.BackupFolder);
        status = await h.Status().HandleAsync();
        Assert.True(status.TipDismissed);

        // A different folder shows it again.
        var other = h.Root + "-elsewhere";
        Directory.CreateDirectory(other);
        await h.SetFolder().HandleAsync(other);
        status = await h.Status().HandleAsync();
        Assert.False(status.TipDismissed);
        Directory.Delete(other);
    }

    [Fact]
    public async Task The_passphrase_change_note_shows_until_a_new_backup()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        await h.MakeBackup().HandleAsync(null);
        var status = await h.Status().HandleAsync();
        Assert.False(status.PassphraseChangedSinceBackup);

        await h.Vault.ChangePassphraseAsync(BackupHarness.Passphrase, BackupHarness.Passphrase2);
        h.Clock.Advance(TimeSpan.FromMinutes(5)); // the passphrase change happens after the backup
        var book = await h.Settings.GetAsync();
        book!.LastPassphraseChangeAtUtc = h.Clock.UtcNow;
        await h.Settings.SaveAsync(book);
        status = await h.Status().HandleAsync();
        Assert.True(status.PassphraseChangedSinceBackup);

        await h.MakeBackup().HandleAsync(null);
        status = await h.Status().HandleAsync();
        Assert.False(status.PassphraseChangedSinceBackup);
    }

    /// <summary>Delegates to the real paths but reports no free space, to exercise the free-space guard.</summary>
    private sealed class StarvedPaths(IBackupPaths inner) : IBackupPaths
    {
        public string DataFolder => inner.DataFolder;
        public string DatabaseFile => inner.DatabaseFile;
        public string BooksKeyVaultFile => inner.BooksKeyVaultFile;
        public string FingerprintKeyFile => inner.FingerprintKeyFile;
        public string UploadsFolder => inner.UploadsFolder;
        public string VaultSettingsFile => inner.VaultSettingsFile;
        public string SafetyCopiesFolder => inner.SafetyCopiesFolder;
        public string StagingRoot => inner.StagingRoot;
        public string BackupIndexFile => inner.BackupIndexFile;
        public string AppVersion => inner.AppVersion;
        public bool IsInsideDataFolder(string path) => inner.IsInsideDataFolder(path);
        public bool IsNetworkPath(string path) => inner.IsNetworkPath(path);
        public bool FolderExistsAndWritable(string path) => inner.FolderExistsAndWritable(path);
        public long FreeSpaceBytes(string path) => 0;
        public string? VolumeRoot(string path) => inner.VolumeRoot(path);
        public int CountSealedDocuments(string uploadsFolder) => inner.CountSealedDocuments(uploadsFolder);
        public IReadOnlyList<string> ListSealedDocumentNames(string uploadsFolder) => inner.ListSealedDocumentNames(uploadsFolder);
    }
}
