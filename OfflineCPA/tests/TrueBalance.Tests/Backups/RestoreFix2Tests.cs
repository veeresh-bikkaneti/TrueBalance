using System.Security.Cryptography;
using System.Text.Json;
using Application.Backups;
using Domain.Enums;
using Infrastructure.Backups;
using Infrastructure.Options;
using Infrastructure.Pii;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>The M8 fix round 2 on PR 79: a roll back that can't finish keeps everything and
/// tries again, the journal says "kept" only after the history is written, the running masker
/// uses the restored fingerprint key at once, and the new-computer folder rule. All data is fake.</summary>
[Collection("BackupSwapSeams")]
public class RestoreFix2Tests
{
    private static SwapJournal? ReadJournal(BackupPaths paths)
    {
        var journalPath = Path.Combine(paths.StagingRoot, "swap.json");
        return File.Exists(journalPath)
            ? DataFolderSwap.ReadJournalFile(journalPath)
            : null;
    }

    private static PiiMasker NewMasker(string fingerprintPath) => new(
        Options.Create(new PiiOptions { FingerprintKeyPath = fingerprintPath }),
        Infrastructure.Pii.Detectors.PiiDetectors.All());

    private static async Task<(byte[] DbHash, List<(string Name, byte[] Hash)> Uploads)> SnapshotAsync(BackupHarness h)
    {
        var dbHash = SHA256.HashData(await File.ReadAllBytesAsync(h.DatabasePath));
        var uploads = Directory.GetFiles(h.Uploads)
            .Select(f => (Path.GetFileName(f), SHA256.HashData(File.ReadAllBytes(f))))
            .OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();
        return (dbHash, uploads);
    }

    private static void AssertSame((byte[] DbHash, List<(string Name, byte[] Hash)> Uploads) before, BackupHarness h)
    {
        Assert.Equal(before.DbHash, SHA256.HashData(File.ReadAllBytes(h.DatabasePath)));
        var after = Directory.GetFiles(h.Uploads)
            .Select(f => (Name: Path.GetFileName(f), Hash: SHA256.HashData(File.ReadAllBytes(f))))
            .OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        Assert.Equal(before.Uploads.Select(u => u.Name), after.Select(u => u.Name));
        foreach (var (name, hash) in before.Uploads)
        {
            Assert.True(after.Any(u => u.Name == name && u.Hash.AsSpan().SequenceEqual(hash)), $"upload {name} changed");
        }
    }

    /// <summary>Crashes the swap mid-way (after the user-assets move), like a power cut.</summary>
    private static async Task CrashMidSwapAsync(BackupHarness h, RestoreSession session)
    {
        DataFolderSwap.AfterMoveHook = relative =>
        {
            if (relative == "user-assets")
            {
                throw new IOException("fake power cut");
            }
        };
        try
        {
            await h.Swap.SwapInAsync(session.StagingDir, Path.Combine(session.StagingDir, "old"));
            Assert.Fail("the hook should have thrown");
        }
        catch (IOException)
        {
        }
        finally
        {
            DataFolderSwap.AfterMoveHook = null;
        }
    }

    // ---- Fix 1: a partly failed roll back keeps the journal and the old books, and the next start finishes ----

    [Fact]
    public async Task A_partly_failed_rollback_keeps_the_journal_and_old_books_until_the_next_start_finishes()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SeedDocumentAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;
        h.Reopen();
        var before = await SnapshotAsync(h);
        var oldDir = Path.Combine(session.StagingDir, "old");

        await CrashMidSwapAsync(h, session);
        Assert.True(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));

        // One move-back fails (a scanner holding the database file for a moment).
        DataFolderSwap.UndoMoveHook = from =>
        {
            if (string.Equals(from, h.DatabasePath, StringComparison.Ordinal))
            {
                throw new IOException("fake scanner hold");
            }
        };
        try
        {
            RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

            var journal = ReadJournal(h.Paths);
            Assert.NotNull(journal);
            Assert.False(journal!.Completed);
            Assert.Equal(DataFolderSwap.PhaseRollbackIncomplete, journal.Phase);
            Assert.Single(journal.Moved); // only the move still to undo remains
            Assert.True(File.Exists(Path.Combine(oldDir, "truebalance.db"))); // the old book is still there
            Assert.True(Directory.Exists(session.StagingDir)); // nothing was swept
            Assert.True(RestoreJournalRecovery.HasIncompleteRollback(h.Paths)); // the vault status reports it

            // The next start, with the fault gone, finishes the roll back.
            DataFolderSwap.UndoMoveHook = null;
            RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

            Assert.False(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));
            Assert.False(RestoreJournalRecovery.HasIncompleteRollback(h.Paths));
            Assert.Empty(Directory.GetDirectories(h.Paths.StagingRoot));
            AssertSame(before, h); // the books are byte-identical to before the restore
        }
        finally
        {
            DataFolderSwap.UndoMoveHook = null;
        }
    }

    [Fact]
    public async Task A_retry_undoes_the_remaining_moves_in_the_right_order_and_the_live_books_survive()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;
        h.Reopen();
        var before = await SnapshotAsync(h);
        var stagingDb = Path.Combine(session.StagingDir, BackupEntries.Database);

        // A full swap ran, so the journal holds both db moves (live->old first, staged->live last).
        await h.Swap.SwapInAsync(session.StagingDir, Path.Combine(session.StagingDir, "old"));

        // The live slot and the staged copy are both held: both db moves fail to come back.
        DataFolderSwap.UndoMoveHook = from =>
        {
            if (string.Equals(from, h.DatabasePath, StringComparison.Ordinal)
                || string.Equals(from, stagingDb, StringComparison.Ordinal))
            {
                throw new IOException("fake scanner hold");
            }
        };
        try
        {
            RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

            var journal = ReadJournal(h.Paths);
            Assert.NotNull(journal);
            Assert.Equal(DataFolderSwap.PhaseRollbackIncomplete, journal!.Phase);
            Assert.Equal(2, journal.Moved.Count); // only the two db moves remain
            // Original journal order: live->old first, staged->live second, so the retry undoes
            // the pair in the right sequence instead of shuttling the old books into staging.
            Assert.StartsWith("F|" + h.DatabasePath + "|", journal.Moved[0], StringComparison.Ordinal);
            Assert.StartsWith("F|" + stagingDb + "|", journal.Moved[1], StringComparison.Ordinal);

            // The retry, with the holds gone: the live books are back and nothing is lost.
            DataFolderSwap.UndoMoveHook = null;
            RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

            Assert.False(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));
            Assert.Empty(Directory.GetDirectories(h.Paths.StagingRoot));
            AssertSame(before, h); // the live database is the original one, byte-identical
        }
        finally
        {
            DataFolderSwap.UndoMoveHook = null;
        }
    }

    [Fact]
    public async Task A_recovery_that_throws_leaves_the_journal_and_every_staging_folder()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;
        h.Reopen();

        await CrashMidSwapAsync(h, session);

        DataFolderSwap.UndoMoveHook = _ => throw new InvalidOperationException("fake recovery failure");
        try
        {
            RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

            Assert.True(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json"))); // the journal stays
            Assert.True(Directory.Exists(session.StagingDir)); // every staging folder stays
            Assert.Contains(Directory.GetDirectories(h.Paths.StagingRoot), d => d == session.StagingDir);
        }
        finally
        {
            DataFolderSwap.UndoMoveHook = null;
        }

        // And the next start still recovers fully.
        RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);
        Assert.False(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));
        Assert.Empty(Directory.GetDirectories(h.Paths.StagingRoot));
    }

    [Fact]
    public async Task An_incomplete_rollback_from_confirm_leaves_the_journal_and_reports_it_instead_of_opening_the_gate()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;
        h.Reopen();
        var before = await SnapshotAsync(h);

        // The restored copy is damaged, so the final check never runs.
        await File.WriteAllBytesAsync(Path.Combine(session.StagingDir, BackupEntries.Database), new byte[] { 1, 2, 3 });

        DataFolderSwap.UndoMoveHook = from =>
        {
            if (string.Equals(from, h.DatabasePath, StringComparison.Ordinal))
            {
                throw new IOException("fake scanner hold");
            }
        };
        try
        {
            var ex = await Assert.ThrowsAsync<BackupException>(() =>
                h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null));

            Assert.Equal(BackupMessages.RollbackIncomplete, ex.Message);
            Assert.True(h.Gate.Active); // the gate stays closed: the restore is not "all well"
            var journal = ReadJournal(h.Paths);
            Assert.NotNull(journal);
            Assert.Equal(DataFolderSwap.PhaseRollbackIncomplete, journal!.Phase);
            Assert.True(RestoreJournalRecovery.HasIncompleteRollback(h.Paths));
        }
        finally
        {
            DataFolderSwap.UndoMoveHook = null;
        }

        RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);
        Assert.False(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));
        AssertSame(before, h);
    }

    // ---- Fix 2: the journal says "kept" only after the history is written ----

    [Fact]
    public async Task A_throw_after_the_summary_match_but_before_the_history_rolls_back_byte_identical()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20)); // history written after the backup
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        h.Reopen();
        var before = await SnapshotAsync(h);

        ConfirmRestore.AfterSummariesMatchHook = () => throw new IOException("fake crash before the history");
        try
        {
            await Assert.ThrowsAsync<BackupException>(() =>
                h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null));
        }
        finally
        {
            ConfirmRestore.AfterSummariesMatchHook = null;
        }

        Assert.False(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));
        Assert.Empty(Directory.GetDirectories(h.Paths.StagingRoot));
        AssertSame(before, h); // rolled back, byte-identical to before the restore

        h.Reopen(); // the confirm closed the database connections
        Assert.Equal(2, (await h.Summaries.ReadLiveSummaryAsync()).Entries);
    }

    [Fact]
    public async Task A_scanner_holding_the_swap_journal_open_does_not_stop_a_restore()
    {
        // BG-285: a virus scanner or indexer opens the journal; Windows then refuses to rename over it.
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);

        FileStream? scanner = null;
        DataFolderSwap.AfterMoveHook = _ => scanner ??= new FileStream(Path.Combine(h.Paths.StagingRoot, "swap.json"),
            FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            var done = await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null);
            Assert.Equal(150m, done.RestoredTotalDebits);
            Assert.NotNull(scanner);
        }
        finally
        {
            DataFolderSwap.AfterMoveHook = null;
            scanner?.Dispose();
        }
    }

    [Fact]
    public void A_journal_line_torn_by_a_crash_falls_back_to_the_line_before_it()
    {
        using var h = new BackupHarness();
        Directory.CreateDirectory(h.Paths.StagingRoot);
        File.WriteAllText(Path.Combine(h.Paths.StagingRoot, "swap.json"),
            "\n{\"StagingDir\":\"a\",\"OldDir\":\"b\",\"Phase\":\"rollback-incomplete\",\"Moved\":[]}\n{\"StagingDir\":\"a");

        Assert.True(RestoreJournalRecovery.HasIncompleteRollback(h.Paths));
    }

    [Fact]
    public async Task A_throw_after_the_final_check_point_keeps_the_restored_books_with_the_history()
    {
        using var h = new BackupHarness();
        var (e1, periodId) = await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        // A change-history row written after the backup.
        var afterBackup = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var (e2, _) = await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.Posted, "EntryPosted", "local", afterBackup, journalEntryId: e2));
        await h.Db.SaveChangesAsync();

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);

        ConfirmRestore.AfterFinalCheckPassedHook = () => throw new IOException("fake crash after the final check");
        ConfirmRestoreResult done;
        try
        {
            // The final check passed and the history is written: the restored books are kept.
            done = await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null);
        }
        finally
        {
            ConfirmRestore.AfterFinalCheckPassedHook = null;
        }

        Assert.Equal(150m, done.RestoredTotalDebits);
        Assert.False(File.Exists(Path.Combine(h.Paths.StagingRoot, "swap.json")));

        h.Reopen();
        await h.Vault.UnlockAsync(BackupHarness.Passphrase);
        h.Keys.RewrapWithVault();
        h.Reopen();
        using var scope = h.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
        var audit = await db.LedgerAuditRecords.OrderBy(r => r.OccurredAtUtc).ToListAsync();
        var restoredRow = audit.Last(r => r.Action == LedgerAction.BackupRestored);
        var postBackupRow = audit.Single(r => r.Action == LedgerAction.Posted && r.JournalEntryId == e2);
        Assert.True(postBackupRow.OccurredAtUtc < restoredRow.OccurredAtUtc); // history first, restore row last
        var entries = await db.JournalEntries.Select(e => e.Id).ToListAsync();
        Assert.Equal(new[] { e1 }, entries); // the post-backup entry is gone; the backup's entry is kept
    }

    // ---- Fix 3: the running masker uses the restored key at once ----

    [Fact]
    public async Task The_running_masker_uses_the_restored_key_without_a_restart()
    {
        using var a = new BackupHarness();
        await a.SeedEntryAsync(150m);
        await a.SetBackupFolderAsync();
        var aMasker = NewMasker(a.Fingerprint);
        const string fakeSsn = "fake ssn 123-45-6789";
        var tokenA = aMasker.Mask(fakeSsn);
        var made = await a.MakeBackup().HandleAsync(null);

        using var b = new BackupHarness(newComputer: true);
        // The masker is built before the restore: on a new computer it creates a fresh key.
        var bMasker = NewMasker(b.Fingerprint);
        var tokenB = bMasker.Mask(fakeSsn);
        Assert.NotEqual(tokenA, tokenB);

        var backupPath = Path.Combine(a.BackupFolder, made.FileName);
        var opened = await b.OpenRestore().HandleFileAsync(backupPath, BackupHarness.Passphrase, recovery: false);
        var done = await b.ConfirmRestore(bMasker).HandleAsync(opened.RestoreId, "", null, null);
        Assert.True(done.NoBooksYet);

        // No restart: the running masker now produces the backup's tokens.
        Assert.Equal(tokenA, bMasker.Mask(fakeSsn));
        Assert.Equal(a.FingerprintKeys.ReadRaw(), b.FingerprintKeys.ReadRaw());
    }

    [Fact]
    public async Task A_failed_restore_that_rolls_back_leaves_the_masker_token_unchanged()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var masker = NewMasker(h.Fingerprint);
        const string fakeSsn = "fake ssn 123-45-6789";
        var tokenBefore = masker.Mask(fakeSsn);
        var made = await h.MakeBackup().HandleAsync(null);
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;

        // Damage the staged copy so the restore fails after the swap.
        await File.WriteAllBytesAsync(Path.Combine(session.StagingDir, BackupEntries.Database), new byte[] { 9, 9, 9 });

        await Assert.ThrowsAsync<BackupException>(() =>
            h.ConfirmRestore(masker).HandleAsync(opened.RestoreId, "RESTORE", null, null));

        Assert.Equal(tokenBefore, masker.Mask(fakeSsn)); // the roll back reloaded the original key
    }

    // ---- Should: the new-computer restore keeps the backup folder when it exists on this computer ----

    [Fact]
    public async Task The_backup_folder_setting_is_kept_when_the_folder_exists_on_the_new_computer()
    {
        using var a = new BackupHarness();
        await a.SeedEntryAsync(150m);
        await a.SetBackupFolderAsync();
        var made = await a.MakeBackup().HandleAsync(null);
        // The backup folder still exists on "this computer" (same path for B's restored setting).

        using var b = new BackupHarness(newComputer: true);
        var opened = await b.OpenRestore().HandleFileAsync(Path.Combine(a.BackupFolder, made.FileName), BackupHarness.Passphrase, recovery: false);
        await b.ConfirmRestore().HandleAsync(opened.RestoreId, "", null, null);

        b.Reopen();
        await b.Vault.UnlockAsync(BackupHarness.Passphrase);
        b.Keys.RewrapWithVault();
        b.Reopen();
        using var scope = b.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
        var restoredBook = await db.BookSettings.FirstOrDefaultAsync();
        Assert.Equal(a.BackupFolder, restoredBook?.BackupFolder);
    }
}
