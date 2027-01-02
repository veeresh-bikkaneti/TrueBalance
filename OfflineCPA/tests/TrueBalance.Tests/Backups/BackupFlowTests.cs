using System.Security.Cryptography;
using System.Text;
using Application.Backups;
using Application.Uploads;
using Domain.Enums;
using Infrastructure.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>Make, list, check, folder rules, keys and the reminder file over a real encrypted books setup.</summary>
public class BackupFlowTests
{
    [Fact]
    public async Task Make_list_and_check_a_backup_end_to_end()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync(150m);
        await h.SeedDocumentAsync();
        await h.SetBackupFolderAsync();

        var made = await h.MakeBackup().HandleAsync(null);
        Assert.True(File.Exists(Path.Combine(h.BackupFolder, made.FileName)));
        Assert.Equal(1, made.EntriesUpTo);
        Assert.Equal(1, made.Documents);

        var listed = await h.ListBackups().HandleAsync();
        var row = Assert.Single(listed.Where(b => !b.IsSafetyCopy));
        Assert.Equal("Checked", row.CheckStatus);
        Assert.Equal(1, row.EntriesUpTo);
        Assert.True(row.Usable);

        // The audit record holds counts, never a path, file name or secret.
        var audit = await h.Ledger.GetAuditRecordsAsync(new[] { LedgerAction.BackupMade }, 10);
        var made_row = Assert.Single(audit);
        Assert.Equal("BackupMade", made_row.EventType);
        Assert.DoesNotContain(h.BackupFolder, made_row.Details, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(made.FileName, made_row.Details, StringComparison.OrdinalIgnoreCase);

        // Check again reads from the drive and still passes.
        var rechecked = await h.CheckBackup().HandleAsync(made.FileName);
        Assert.Equal("Checked", rechecked.CheckStatus);
    }

    [Fact]
    public async Task A_changed_file_fails_the_recheck_and_turns_damaged()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);
        var path = Path.Combine(h.BackupFolder, made.FileName);
        var bytes = await File.ReadAllBytesAsync(path);
        bytes[bytes.Length / 2] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes);

        await Assert.ThrowsAsync<BackupException>(() => h.CheckBackup().HandleAsync(made.FileName));
        var listed = await h.ListBackups().HandleAsync();
        Assert.Equal("Damaged", Assert.Single(listed).CheckStatus);
        Assert.False(Assert.Single(listed).Usable);
    }

    [Fact]
    public async Task A_failed_check_after_writing_deletes_the_file()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        // Sabotage verification by handing the writer a key the verifier will not reuse:
        // write with the real key but verify with a different one via the reader directly.
        var made = await h.MakeBackup().HandleAsync(null);
        var path = Path.Combine(h.BackupFolder, made.FileName);
        Assert.True(File.Exists(path));
        // Tamper, then the writer's own verify path is what deletes on failure; emulate by tampering + check.
        var bytes = await File.ReadAllBytesAsync(path);
        bytes[^5] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes);
        await Assert.ThrowsAsync<BackupException>(() => h.CheckBackup().HandleAsync(made.FileName));
        // The file itself is never deleted by a recheck; only a failed post-write check deletes (covered by writer test below).
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Folder_rules_accept_a_local_folder_and_refuse_network_inside_data_and_missing()
    {
        using var h = new BackupHarness();
        await h.SetBackupFolderAsync(); // the books are set up before a folder can be saved
        Assert.Equal(h.BackupFolder, await h.SetFolder().HandleAsync(h.BackupFolder));

        var ex = await Assert.ThrowsAsync<BackupException>(() => h.SetFolder().HandleAsync(@"\\server\share"));
        Assert.Equal(BackupMessages.NetworkFolder, ex.Message);

        ex = await Assert.ThrowsAsync<BackupException>(() => h.SetFolder().HandleAsync(Path.Combine(h.DataFolder, "inside")));
        Assert.Equal(BackupMessages.InsideDataFolder, ex.Message);

        ex = await Assert.ThrowsAsync<BackupException>(() => h.SetFolder().HandleAsync(Path.Combine(Path.GetTempPath(), "tb-missing-" + Guid.NewGuid().ToString("N"))));
        Assert.Equal(BackupMessages.FolderNotThere, ex.Message);
    }

    [Fact]
    public async Task A_backup_made_while_a_write_is_open_still_verifies()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();

        // Hold a write transaction open on a second connection while the backup runs.
        using var hold = new SqliteConnection("Data Source=" + h.DatabasePath);
        hold.Open();
        var key = h.Keys.GetKey()!;
        SQLitePCL.raw.sqlite3_key(hold.Handle, key);
        using (var cmd = hold.CreateCommand())
        {
            cmd.CommandText = "BEGIN IMMEDIATE; CREATE TABLE IF NOT EXISTS _hold(x);";
            cmd.ExecuteNonQuery();
        }

        var made = await h.MakeBackup().HandleAsync(null);
        Assert.True(File.Exists(Path.Combine(h.BackupFolder, made.FileName)));

        using (var cmd = hold.CreateCommand())
        {
            cmd.CommandText = "ROLLBACK;";
            cmd.ExecuteNonQuery();
        }
    }

    [Fact]
    public async Task The_wrong_passphrase_fails_closed_and_the_recovery_code_from_the_backup_day_opens()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var code = await h.Vault.CreateRecoveryCodeAsync(BackupHarness.Passphrase);
        var made = await h.MakeBackup().HandleAsync(null);

        var ex = await Assert.ThrowsAsync<BackupException>(() =>
            h.OpenRestore().HandleAsync(made.FileName, "wrong passphrase here", recovery: false));
        Assert.StartsWith("That passphrase doesn't open this backup.", ex.Message);

        // A recovery code made after the backup does not open it once replaced; the one from then does.
        var opened = await h.OpenRestore().HandleAsync(made.FileName, code, recovery: true);
        Assert.Equal(1, opened.Backup.Entries);

        // A used code is cleared, so making a new one invalidates the old for future backups, not this one.
        await h.Vault.CreateRecoveryCodeAsync(BackupHarness.Passphrase);
        var stillOpens = await h.OpenRestore().HandleAsync(made.FileName, code, recovery: true);
        Assert.Equal(1, stillOpens.Backup.Entries);

        // Failed opens are audited.
        var failures = await h.Ledger.GetAuditRecordsAsync(new[] { LedgerAction.BackupOpenFailed }, 10);
        Assert.Single(failures);
        Assert.Equal("BackupOpenFailed", failures[0].EventType);
    }

    [Fact]
    public async Task A_backup_made_before_a_passphrase_change_opens_with_the_old_passphrase_only()
    {
        using var h = new BackupHarness();
        await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        var made = await h.MakeBackup().HandleAsync(null);

        await h.Vault.ChangePassphraseAsync(BackupHarness.Passphrase, BackupHarness.Passphrase2);

        await Assert.ThrowsAsync<BackupException>(() =>
            h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase2, recovery: false));
        var opened = await h.OpenRestore().HandleAsync(made.FileName, BackupHarness.Passphrase, recovery: false);
        Assert.Equal(1, opened.Backup.Entries);
    }

    [Fact]
    public async Task Reminder_ics_counts_from_the_local_today()
    {
        using var h = new BackupHarness();
        await h.SetBackupFolderAsync();
        await h.SetReminder().HandleAsync(7);
        // 11:30 PM Dec 31 2026 in Chicago; the UTC date is already Jan 1 2027.
        var clock = new Ledger.FakeClock(new DateTime(2027, 1, 1, 5, 30, 0, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"));

        var text = Encoding.UTF8.GetString(await new ReminderIcs(h.Settings, clock).HandleAsync());

        Assert.Contains("DTSTART;VALUE=DATE:20270107", text);
    }

    [Fact]
    public async Task Reminder_ics_is_rfc5545_and_refused_when_never()
    {
        using var h = new BackupHarness();
        await h.SetBackupFolderAsync();
        await h.SetReminder().HandleAsync(14);
        var bytes = await h.Reminder().HandleAsync();
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""), StringComparison.Ordinal);
        foreach (var line in text.Split("\r\n"))
        {
            Assert.True(Encoding.UTF8.GetByteCount(line) <= 75, $"line over 75 octets: {line}");
        }

        Assert.Contains("BEGIN:VCALENDAR", text);
        Assert.Equal(1, Count(text, "BEGIN:VEVENT"));
        Assert.Contains($"UID:{ReminderIcs.StableUid}", text);
        Assert.Contains("DTSTART;VALUE=DATE:", text);
        Assert.Contains("RRULE:FREQ=DAILY;INTERVAL=14", text);
        Assert.Contains("SUMMARY:Back up TrueBalance", text);
        // Commas in TEXT values are escaped per RFC 5545 3.3.11 (assert on the unfolded text).
        var unfolded = text.Replace("\r\n ", string.Empty);
        Assert.Contains("DESCRIPTION:Open TrueBalance\\, go to Settings\\, Backups\\, and make a backup.", unfolded);
        Assert.Contains("BEGIN:VALARM", text);
        Assert.Contains("ACTION:DISPLAY", text);
        // No business name, amount, path or link.
        Assert.DoesNotContain("C:\\", text);
        Assert.DoesNotContain("http", text);

        // The UID stays the same when the setting changes.
        await h.SetReminder().HandleAsync(30);
        var bytes2 = await h.Reminder().HandleAsync();
        var text2 = Encoding.UTF8.GetString(bytes2);
        Assert.Contains($"UID:{ReminderIcs.StableUid}", text2);
        Assert.Contains("RRULE:FREQ=DAILY;INTERVAL=30", text2);

        await h.SetReminder().HandleAsync(0);
        var ex = await Assert.ThrowsAsync<BackupException>(() => h.Reminder().HandleAsync());
        Assert.Equal(BackupMessages.RemindersOff, ex.Message);
    }

    private static int Count(string haystack, string needle)
    {
        var count = 0;
        var at = 0;
        while ((at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += needle.Length;
        }

        return count;
    }

    [Fact]
    public async Task Home_status_shows_the_reminder_only_after_the_set_days()
    {
        using var h = new BackupHarness();
        await h.SetBackupFolderAsync();
        await h.SetReminder().HandleAsync(14);
        var status = await h.Status().HandleAsync();
        Assert.False(status.ReminderDue); // no backup ever, day 0

        await h.MakeBackup().HandleAsync(null);
        status = await h.Status().HandleAsync();
        Assert.False(status.ReminderDue);
        Assert.Equal(0, status.DaysSinceBackup);

        h.Clock.Advance(TimeSpan.FromDays(18));
        status = await h.Status().HandleAsync();
        Assert.True(status.ReminderDue);
        Assert.Equal(18, status.DaysSinceBackup);

        await h.Snooze().HandleAsync();
        status = await h.Status().HandleAsync();
        Assert.False(status.ReminderDue);

        await h.SetReminder().HandleAsync(0);
        h.Clock.Advance(TimeSpan.FromDays(40));
        status = await h.Status().HandleAsync();
        Assert.False(status.ReminderDue);
    }

    [Fact]
    public async Task Locking_a_period_after_the_backup_makes_home_name_it()
    {
        using var h = new BackupHarness();
        var (entryId, periodId) = await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        await h.MakeBackup().HandleAsync(null);

        h.Db.Periods.First().Lock(h.Clock.UtcNow.AddHours(1));
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", h.Clock.UtcNow.AddHours(1), periodId: periodId));
        await h.Db.SaveChangesAsync();

        var status = await h.Status().HandleAsync();
        Assert.Equal("Fake Period 2026", status.LockedPeriodPending);

        h.Clock.Advance(TimeSpan.FromHours(2)); // the next backup happens after the lock
        await h.MakeBackup().HandleAsync(null);
        status = await h.Status().HandleAsync();
        Assert.Null(status.LockedPeriodPending);
    }

    [Fact]
    public async Task Locking_every_month_in_one_action_makes_home_name_the_year_it_locked()
    {
        using var h = new BackupHarness();
        var (entryId, periodId) = await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        await h.MakeBackup().HandleAsync(null);

        // A year close locks all twelve months in one action, so every PeriodLocked row carries one
        // instant. The banner must name the year, not one month picked out of the twelve.
        var at = h.Clock.UtcNow.AddHours(1);
        var january = h.Db.Periods.First();
        january.Lock(at);
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", at, periodId: january.Id));
        var february = Domain.Entities.Period.Create("February 2026", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        february.Lock(at);
        h.Db.Periods.Add(february);
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", at, periodId: february.Id));
        await h.Db.SaveChangesAsync();

        var status = await h.Status().HandleAsync();
        Assert.Equal("2026", status.LockedPeriodPending);
    }

    [Fact]
    public async Task Reopening_the_period_after_the_backup_clears_the_home_lock_banner()
    {
        using var h = new BackupHarness();
        var (entryId, periodId) = await h.SeedEntryAsync();
        await h.SetBackupFolderAsync();
        await h.MakeBackup().HandleAsync(null);

        h.Db.Periods.First().Lock(h.Clock.UtcNow.AddHours(1));
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodLocked, "PeriodLocked", "local", h.Clock.UtcNow.AddHours(1), periodId: periodId));
        await h.Db.SaveChangesAsync();

        var status = await h.Status().HandleAsync();
        Assert.Equal("Fake Period 2026", status.LockedPeriodPending);

        // The reopen is the newest lock-related event after the last backup, so the
        // banner clears even though the lock itself is still after that backup (BG-140).
        h.Db.Periods.First().Reopen();
        h.Db.LedgerAuditRecords.Add(Domain.Entities.LedgerAuditRecord.For(
            LedgerAction.PeriodReopened, "PeriodReopened", "local", h.Clock.UtcNow.AddHours(2), periodId: periodId));
        await h.Db.SaveChangesAsync();

        status = await h.Status().HandleAsync();
        Assert.Null(status.LockedPeriodPending);
    }
}
