using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Backups;
using Application.Networking;
using Domain.Enums;
using Infrastructure.Backups;
using Infrastructure.Options;
using Infrastructure.Pii;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>The M8 fix round on PR 79: sealed fingerprint key, swap journal, new-computer restore,
/// full compare, per-account final check, header bounds, staging cleanup, UNLOCK confirm, history.</summary>
[Collection("BackupSwapSeams")]
public class RestoreFixTests
{
    // ---- Fix 1: the fingerprint key travels sealed, never as the DPAPI-locked file ----

    [Fact]
    public async Task Backup_carries_the_fingerprint_key_sealed_and_never_raw()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var path = Path.Combine(h.BackupFolder, made.FileName);

        var dataKey = h.Vault.CurrentDataKey();
        var verified = await h.Reader.VerifyAsync(path, dataKey);
        Assert.Contains(verified.Entries, e => e.Name == BackupEntries.FingerprintKeySealed);
        Assert.DoesNotContain(verified.Entries, e => e.Name == BackupEntries.FingerprintKey);

        // The sealed entry never holds the raw key in plain form.
        var raw = h.FingerprintKeys.ReadRaw();
        var extract = Directory.CreateTempSubdirectory("tb-extract-").FullName;
        try
        {
            await h.Reader.ExtractToAsync(path, dataKey, extract);
            var sealedBytes = await File.ReadAllBytesAsync(Path.Combine(extract, BackupEntries.FingerprintKeySealed));
            Assert.False(Contains(sealedBytes, raw));
            // And it opens with the backup's data key back to the raw key.
            var opened = h.BackupKeys.OpenWithDataKey(dataKey, BackupKeyPurposes.FingerprintKey, sealedBytes);
            Assert.Equal(raw, opened);
        }
        finally
        {
            Directory.Delete(extract, recursive: true);
        }
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length && match; j++)
            {
                match = haystack[i + j] == needle[j];
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }

    // ---- Fix 3 + Fix 1: restore on a new computer, from a read-only file, no vault yet ----

    [Fact]
    public async Task Restore_on_a_new_computer_by_file_path_needs_no_safety_copy_and_no_typed_restore()
    {
        using var a = new BackupHarness();
        var (e1, periodId) = await a.SeedEntryAsync(150m);
        await a.SeedDocumentAsync();
        var period = await a.Db.Periods.FirstAsync();
        period.Lock(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
        a.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), periodId: periodId));
        await a.Db.SaveChangesAsync();
        await a.SetBackupFolderAsync();
        var aKey = a.FingerprintKeys.ReadRaw();
        var made = await a.MakeBackup().HandleAsync(null);

        // A read-only folder (like a read-only USB stick) works: the file is only read.
        var roDir = Directory.CreateTempSubdirectory("tb-ro-").FullName;
        var roFile = Path.Combine(roDir, made.FileName);
        File.Copy(Path.Combine(a.BackupFolder, made.FileName), roFile);
        // The drive is unplugged after the backup: the saved folder no longer exists on this computer.
        Directory.Delete(a.BackupFolder, recursive: true);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(roDir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            File.SetUnixFileMode(roFile, UnixFileMode.UserRead);
        }

        try
        {
            using var b = new BackupHarness(newComputer: true);
            Assert.False(b.Vault.Created);

            var opened = await b.OpenRestore().HandleFileAsync(roFile, BackupHarness.Passphrase, recovery: false);
            Assert.True(opened.NoBooksYet);
            Assert.Equal(0, opened.Current.Entries);
            Assert.Equal(1, opened.Backup.Entries);
            Assert.False(opened.Compare.TouchesLockedPeriods);

            // No typed RESTORE: there is nothing to replace. Checked on the server (vault does not exist).
            var done = await b.ConfirmRestore().HandleAsync(opened.RestoreId, "", null, "fake new computer");
            Assert.True(done.NoBooksYet);
            Assert.Equal(string.Empty, done.SafetyCopyFileName);
            Assert.False(b.Vault.IsUnlocked);

            // The fingerprint key was written through B's own store and equals A's key.
            Assert.Equal(aKey, b.FingerprintKeys.ReadRaw());

            // The books open with A's passphrase; entries, locked period and audit row match A.
            b.Keys.GetKey();
            await b.Vault.UnlockAsync(BackupHarness.Passphrase);
            b.Keys.RewrapWithVault();
            b.Reopen();
            using var scope = b.Provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
            var entries = await db.JournalEntries.ToListAsync();
            Assert.Single(entries);
            Assert.Equal(e1, entries[0].Id);
            var periods = await db.Periods.ToListAsync();
            Assert.Single(periods);
            Assert.True(periods[0].IsLocked);

            var audit = await db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.BackupRestored).ToListAsync();
            var row = Assert.Single(audit);
            Assert.StartsWith("Restored backup from ", row.Details);
            Assert.EndsWith("UTC", row.Details.Split(". Reason:")[0]);
            Assert.DoesNotContain(a.DataFolder, row.Details, StringComparison.OrdinalIgnoreCase);

            // The saved backup folder from the old computer was cleared: it does not exist here.
            var restoredBook = await db.BookSettings.FirstOrDefaultAsync();
            Assert.True(string.IsNullOrEmpty(restoredBook?.BackupFolder));

            // The masker works with the restored key: a fake SSN is masked.
            var masker = new PiiMasker(
                Options.Create(new PiiOptions { FingerprintKeyPath = b.Fingerprint }),
                Infrastructure.Pii.Detectors.PiiDetectors.All());
            Assert.DoesNotContain("123-45-6789", masker.Mask("fake ssn 123-45-6789"));
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(roDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                File.SetUnixFileMode(roFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            Directory.Delete(roDir, recursive: true);
        }
    }

    [Fact]
    public async Task Open_file_refuses_network_paths_and_missing_files()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var good = Path.Combine(h.BackupFolder, made.FileName);

        Assert.Equal(good, FolderRules.ResolveBackupFilePath(h.Paths, good));

        var missing = await Assert.ThrowsAsync<BackupException>(() =>
            Task.FromResult(FolderRules.ResolveBackupFilePath(h.Paths, Path.Combine(h.BackupFolder, "nope.tbbackup"))));
        Assert.Equal(BackupMessages.BackupFileMissing, missing.Message);

        var unc = await Assert.ThrowsAsync<BackupException>(() =>
            Task.FromResult(FolderRules.ResolveBackupFilePath(h.Paths, @"\\server\share\x.tbbackup")));
        Assert.Equal(BackupMessages.NetworkFolder, unc.Message);

        await Assert.ThrowsAsync<BackupException>(() =>
            Task.FromResult(FolderRules.ResolveBackupFilePath(h.Paths, good + ".txt")));
    }

    // ---- Fix 2: the swap journal rolls a crash back at startup ----

    [Fact]
    public async Task A_crash_mid_swap_is_rolled_back_at_startup_and_the_books_are_byte_identical()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SeedDocumentAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;

        h.Reopen();
        var dbHashBefore = SHA256.HashData(await File.ReadAllBytesAsync(h.DatabasePath));
        var uploadsBefore = Directory.GetFiles(h.Uploads)
            .Select(f => (Path.GetFileName(f), SHA256.HashData(File.ReadAllBytes(f))))
            .OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();

        var journalPath = Path.Combine(h.Paths.StagingRoot, "swap.json");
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

        Assert.True(File.Exists(journalPath));
        RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

        Assert.False(File.Exists(journalPath));
        Assert.Equal(dbHashBefore, SHA256.HashData(await File.ReadAllBytesAsync(h.DatabasePath)));
        var uploadsAfter = Directory.GetFiles(h.Uploads)
            .Select(f => (Path.GetFileName(f), SHA256.HashData(File.ReadAllBytes(f))))
            .OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();
        Assert.Equal(uploadsBefore.Select(u => u.Item1), uploadsAfter.Select(u => u.Item1));
        foreach (var (name, hash) in uploadsBefore)
        {
            Assert.True(uploadsAfter.Any(u => u.Item1 == name && u.Item2.SequenceEqual(hash)), $"upload {name} changed");
        }
        Assert.Empty(Directory.GetDirectories(h.Paths.StagingRoot)); // leftover staging swept
    }

    [Fact]
    public async Task A_crash_after_the_final_check_keeps_the_restored_books()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var session = h.Sessions.Get(Guid.ParseExact(opened.RestoreId, "N"), h.Clock.UtcNow)!;
        var stagedDbHash = SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(session.StagingDir, BackupEntries.Database)));

        h.Reopen();
        var swap = new DataFolderSwap(h.Paths);
        await swap.SwapInAsync(session.StagingDir, Path.Combine(session.StagingDir, "old"));
        swap.FinalCheckPassed();

        // "Crash" before CompleteSwap: the journal stays on disk.
        var journalPath = Path.Combine(h.Paths.StagingRoot, "swap.json");
        Assert.True(File.Exists(journalPath));
        RestoreJournalRecovery.RecoverAtStartup(h.Paths, null);

        Assert.False(File.Exists(journalPath));
        // The restored books are kept, not rolled back.
        Assert.Equal(stagedDbHash, SHA256.HashData(await File.ReadAllBytesAsync(h.DatabasePath)));
    }

    // ---- Fix 6: staging is cleaned up on every exit path ----

    [Fact]
    public async Task An_expired_restore_session_leaves_no_staging_folder()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var id = Guid.ParseExact(opened.RestoreId, "N");
        var staging = h.Sessions.Get(id, h.Clock.UtcNow)!.StagingDir;
        Assert.True(Directory.Exists(staging));

        h.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Null(h.Sessions.Get(id, h.Clock.UtcNow));
        Assert.False(Directory.Exists(staging));
    }

    // ---- Fix 7: a tampered key-slot header fails fast ----

    [Fact]
    public async Task A_tampered_key_slot_header_fails_fast_as_damaged_with_one_audit_row()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var path = Path.Combine(h.BackupFolder, made.FileName);

        await RewriteHeaderAsync(path, iterations: int.MaxValue);
        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false));
        Assert.Equal(BackupMessages.Damaged, ex.Message);

        await RewriteHeaderAsync(path, iterations: 600_000, omitSalt: true);
        ex = await Assert.ThrowsAsync<BackupException>(() =>
            h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false));
        Assert.Equal(BackupMessages.Damaged, ex.Message);

        var failed = await h.Ledger.GetAuditRecordsAsync(new[] { LedgerAction.BackupOpenFailed }, 10);
        Assert.Equal(2, failed.Count);
    }

    private static async Task RewriteHeaderAsync(string path, int iterations, bool omitSalt = false)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        var headerLen = BitConverter.ToInt32(bytes, 6);
        using var doc = JsonDocument.Parse(bytes.AsMemory(10, headerLen));
        var root = doc.RootElement;
        var salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        var sealedKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var wrap = omitSalt
            ? $"{{\"SealedKey\":\"{sealedKey}\"}}"
            : $"{{\"Salt\":\"{salt}\",\"SealedKey\":\"{sealedKey}\"}}";
        var vaultJson = $$"""{"Version":2,"Kdf":"PBKDF2-HMAC-SHA256","Iterations":{{iterations}},"Passphrase":{{wrap}}}""";
        var newHeader = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
        {
            ["Magic"] = root.GetProperty("Magic").GetString(),
            ["Version"] = root.GetProperty("Version").GetInt32(),
            ["SchemaId"] = root.GetProperty("SchemaId").GetString(),
            ["MadeAtUtc"] = root.GetProperty("MadeAtUtc").GetString(),
            ["AppVersion"] = root.GetProperty("AppVersion").GetString(),
            ["HkdfSalt"] = root.GetProperty("HkdfSalt").GetString(),
            ["VaultSlots"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(vaultJson)),
        });
        var prefix = new byte[10];
        Encoding.ASCII.GetBytes("TBBK").CopyTo(prefix, 0);
        BitConverter.GetBytes((ushort)1).CopyTo(prefix, 4);
        BitConverter.GetBytes(newHeader.Length).CopyTo(prefix, 6);
        await using var output = new FileStream(path, FileMode.Create, FileAccess.Write);
        await output.WriteAsync(prefix);
        await output.WriteAsync(newHeader);
        await output.WriteAsync(bytes.AsMemory(10 + headerLen));
    }

    // ---- Fix 4: the compare names every differing count ----

    [Fact]
    public void The_compare_counts_every_differing_kind_and_flags_locked_periods()
    {
        PeriodLockInfo Period(string name, bool locked) => new(name, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), locked, locked ? new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc) : null, 100m);

        var backup = new BackupBooksSummary(
            10, new DateOnly(2026, 11, 1), 2, new[] { Period("Fake Period 2026", locked: false) },
            500m, 500m, -50m,
            Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToList(),
            new[] { "a.enc" },
            Trips: 5, Expenses: 2, Vendors: 1, PaymentLinks: 1, PaperRecords: 3, Accounts: 4);
        var liveIds = backup.EntryIds.Append(Guid.NewGuid()).ToList(); // one extra live entry, dated inside the locked period
        var live = new BackupBooksSummary(
            11, new DateOnly(2026, 11, 20), 3, new[] { Period("Fake Period 2026", locked: true) },
            600m, 600m, -40m,
            liveIds,
            new[] { "a.enc", "b.enc" },
            Trips: 9, Expenses: 5, Vendors: 4, PaymentLinks: 2, PaperRecords: 3, Accounts: 4,
            EntryDates: liveIds.Select(id => new EntryDateInfo(id, new DateOnly(2026, 6, 15))).ToList());

        var compare = OpenRestore.Compare(live, backup);
        Assert.Equal(1, compare.RemovedEntries);
        Assert.Equal(1, compare.RemovedDocuments);
        Assert.Equal(4, compare.RemovedTrips);
        Assert.Equal(3, compare.RemovedExpenses);
        Assert.Equal(3, compare.RemovedVendors);
        Assert.Equal(1, compare.RemovedPaymentLinks);
        Assert.Equal(0, compare.RemovedPaperRecords);
        Assert.Equal(0, compare.RemovedAccounts);
        Assert.True(compare.TouchesLockedPeriods);
        Assert.Equal(new[] { "Fake Period 2026" }, compare.LockedPeriodsToReopen);

        // A matching pair touches nothing.
        var clean = OpenRestore.Compare(backup, backup);
        Assert.False(clean.TouchesLockedPeriods);
        Assert.Equal(0, clean.RemovedEntries + clean.RemovedTrips + clean.RemovedExpenses);
    }

    [Fact]
    public async Task Returned_documents_counts_backup_documents_missing_from_the_live_books()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SeedDocumentAsync();
        await h.SeedDocumentAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        // One sealed document is removed from the live books after the backup.
        var doc = Directory.GetFiles(h.Uploads).First(f => BackupEntries.IsSealedDocumentFileName(Path.GetFileName(f)));
        File.Delete(doc);

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        Assert.Equal(1, opened.Compare.ReturnedDocuments); // the old code compared the backup's list with itself and always got 0
        Assert.Equal(0, opened.Compare.RemovedDocuments);
    }

    // ---- Fix 8: per-account final check and the removed-entries CSV columns ----

    [Fact]
    public void The_final_check_compares_per_account_balances_not_just_the_totals()
    {
        var backup = new BackupBooksSummary(
            1, null, 0, Array.Empty<PeriodLockInfo>(), 100m, 100m, -100m,
            new[] { Guid.NewGuid() }, Array.Empty<string>(),
            AccountBalances: new[]
            {
                new AccountBalanceInfo("1000", "Fake Checking", -100m),
                new AccountBalanceInfo("5000", "Fake Expense", 100m),
            });
        var identical = ConfirmRestore.SummariesMatch(backup, backup);
        Assert.True(identical);

        // Same grand totals, different per-account split: a reclass must fail the check.
        var reclassed = backup with
        {
            AccountBalances = new[]
            {
                new AccountBalanceInfo("1000", "Fake Checking", -100m),
                new AccountBalanceInfo("5000", "Fake Expense", 50m),
                new AccountBalanceInfo("5001", "Fake Expense 2", 50m),
            },
        };
        Assert.False(ConfirmRestore.SummariesMatch(reclassed, backup));
    }

    [Fact]
    public async Task The_removed_entries_csv_has_account_name_status_and_reversal_columns()
    {
        using var h = new BackupHarness();
        var (e1, _) = await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var (e2, _) = await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        var csv = Encoding.UTF8.GetString(await h.RemovedCsv().HandleAsync(opened.RestoreId));
        Assert.Contains("Account name", csv);
        Assert.Contains("Status", csv);
        Assert.Contains("Reverses entry", csv);
        Assert.Contains("Reversal also removed", csv);
        Assert.Contains(e2.ToString(), csv);
        Assert.Contains("Posted", csv);
        Assert.Contains("5000", csv); // account code of the fake expense
    }

    // ---- Fix 13: locked periods need UNLOCK and the history is kept ----

    [Fact]
    public async Task The_restored_history_holds_the_rows_written_after_the_backup_then_the_restore_row()
    {
        using var h = new BackupHarness();
        var (e1, periodId) = await h.SeedEntryAsync(150m);
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        var (e2, _) = await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));
        var period = await h.Db.Periods.FirstAsync();
        var lockedAt = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        period.Lock(lockedAt);
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", lockedAt, periodId: periodId));
        await h.Db.SaveChangesAsync();

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        Assert.True(opened.Compare.TouchesLockedPeriods);

        // Without UNLOCK: 409 conflict, nothing changes.
        await Assert.ThrowsAsync<BackupConflictException>(() =>
            h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null));
        Assert.Equal(2, (await h.Summaries.ReadLiveSummaryAsync()).Entries);

        var done = await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", $"UNLOCK {period.Name}", null);
        Assert.True(done.ReopenedLockedPeriods);

        h.Reopen();
        await h.Vault.UnlockAsync(BackupHarness.Passphrase);
        h.Keys.RewrapWithVault();
        h.Reopen();
        using var scope = h.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
        var audit = await db.LedgerAuditRecords.OrderBy(r => r.OccurredAtUtc).ToListAsync();
        var restoredRow = audit.Last(r => r.Action == LedgerAction.BackupRestored);
        Assert.Contains($"Reopened: {period.Name}", restoredRow.Details);
        // The PeriodLocked row written after the backup is in the restored history, before the restore row.
        var lockedRow = audit.Single(r => r.Action == LedgerAction.PeriodLocked);
        Assert.Equal(lockedAt, lockedRow.OccurredAtUtc);
        Assert.True(lockedRow.OccurredAtUtc < restoredRow.OccurredAtUtc);
        // The entry written after the backup is gone; the backup's entry is there.
        var entries = await db.JournalEntries.Select(e => e.Id).ToListAsync();
        Assert.Equal(new[] { e1 }, entries);
    }

    [Fact]
    public async Task Audit_rows_written_before_the_backup_are_not_reinserted_into_the_restored_books()
    {
        using var h = new BackupHarness();
        var (e1, periodId) = await h.SeedEntryAsync(150m);
        // A change-history row from before the backup (the real app writes one per posted entry).
        var beforeBackup = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.Posted, "EntryPosted", "local", beforeBackup, journalEntryId: e1, periodId: periodId));
        await h.Db.SaveChangesAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        var (e2, _) = await h.SeedEntryAsync(999m, date: new DateOnly(2026, 11, 20));
        var afterBackup = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.Posted, "EntryPosted", "local", afterBackup, journalEntryId: e2));
        await h.Db.SaveChangesAsync();

        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        Assert.Equal(beforeBackup, opened.Backup.LastAuditAtUtc); // the store really fills the watermark
        var done = await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null);
        Assert.Equal(150m, done.RestoredTotalDebits);

        h.Reopen();
        await h.Vault.UnlockAsync(BackupHarness.Passphrase);
        h.Keys.RewrapWithVault();
        h.Reopen();
        using var scope = h.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
        var audit = await db.LedgerAuditRecords.OrderBy(r => r.OccurredAtUtc).ToListAsync();
        // The pre-backup row appears exactly once (from the backup; not re-inserted), the post-backup row was appended, then the restore row.
        Assert.Single(audit, r => r.Action == LedgerAction.Posted && r.JournalEntryId == e1);
        Assert.Single(audit, r => r.Action == LedgerAction.Posted && r.JournalEntryId == e2 && r.OccurredAtUtc == afterBackup);
        Assert.Single(audit, r => r.Action == LedgerAction.BackupRestored);
    }

    // ---- Fix 9: the whole backup flow records zero network-gate attempts ----

    [Fact]
    public async Task A_full_make_check_restore_run_records_zero_network_gate_attempts()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SeedDocumentAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        await h.CheckBackup().HandleAsync(made.FileName);
        await h.Reminder().HandleAsync();
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        await h.ConfirmRestore().HandleAsync(opened.RestoreId, "RESTORE", null, null);

        h.Reopen();
        await h.Vault.UnlockAsync(BackupHarness.Passphrase);
        h.Keys.RewrapWithVault();
        h.Reopen();
        var attempts = await new GetNetworkAttempts(h.Ledger).HandleAsync(null);
        Assert.Equal(0, attempts.Blocked + attempts.Allowed);
    }
}
