using Application.Interfaces;
using Domain.Enums;

namespace Application.Backups;

/// <summary>Sets the backup folder after the folder rules pass, and saves it in the book settings.</summary>
public sealed class SetBackupFolder(IBackupPaths paths, IBookSettingsStore settings)
{
    public async Task<string> HandleAsync(string folder, CancellationToken ct = default)
    {
        FolderRules.ValidateForWrite(paths, folder);
        var full = Path.GetFullPath(folder);
        var book = await settings.GetAsync(ct) ?? throw new BackupException("Set up your books first.");
        book.BackupFolder = full;
        await settings.SaveAsync(book, ct);
        return full;
    }
}

/// <summary>Reads the backup status Home and the Backups tab show: reminder due, locked period pending, second-copy tip, passphrase note.</summary>
public sealed class GetBackupStatus(
    IBackupPaths paths,
    IBookSettingsStore settings,
    ILedgerStore ledger,
    IClock clock)
{
    public async Task<BackupStatus> HandleAsync(CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var now = clock.UtcNow;
        var folder = book?.BackupFolder ?? string.Empty;
        var last = book?.LastBackupAtUtc;
        var since = last ?? book?.LastPassphraseChangeAtUtc ?? now;
        var daysSince = Math.Max(0, (int)(now - since).TotalDays);
        var reminderDays = book?.BackupReminderDays ?? 14;
        var reminderDue = reminderDays > 0
            && daysSince >= reminderDays
            && now >= (book?.BackupRemindAfterUtc ?? DateTime.MinValue);

        string? lockedPending = null;
        var lastBackup = book?.LastBackupAtUtc ?? DateTime.MinValue;
        // The newest lock-related event after the last backup decides the banner: a lock
        // names its period, and a later reopen clears it again.
        var lockEvents = await ledger.GetAuditRecordsAsync(new[] { LedgerAction.PeriodLocked, LedgerAction.PeriodReopened }, 50, ct);
        var latest = lockEvents.FirstOrDefault(l => l.OccurredAtUtc > lastBackup);
        if (latest is { Action: LedgerAction.PeriodLocked, PeriodId: { } periodId })
        {
            var period = await ledger.FindPeriodAsync(periodId, ct);
            // F3: a year close locks all twelve months in one action, so all twelve events carry the same
            // instant. Naming one of them picks a month at random; name the year that was locked instead.
            var sameInstant = lockEvents.Count(l =>
                l.Action == LedgerAction.PeriodLocked && l.OccurredAtUtc == latest.OccurredAtUtc);
            lockedPending = period is null ? null
                : sameInstant > 1 ? $"{period.StartDate.Year}"
                : period.Name;
        }

        var sameVolume = !string.IsNullOrWhiteSpace(folder)
            && paths.VolumeRoot(folder) is { } a
            && paths.VolumeRoot(paths.DataFolder) is { } b
            && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        return new BackupStatus(
            folder,
            last,
            reminderDays,
            book?.BackupRemindAfterUtc,
            daysSince,
            reminderDue,
            lockedPending,
            sameVolume,
            string.Equals(book?.BackupTipDismissedForFolder, folder, StringComparison.OrdinalIgnoreCase),
            book?.LastPassphraseChangeAtUtc is { } changed && changed > (last ?? DateTime.MinValue));
    }
}

/// <summary>Sets the reminder days (7, 14, 30, or 0 for Never).</summary>
public sealed class SetBackupReminder(IBookSettingsStore settings, IClock clock)
{
    public async Task<int> HandleAsync(int days, CancellationToken ct = default)
    {
        if (days is not (7 or 14 or 30 or 0))
        {
            throw new BackupException("Pick 7, 14, 30 days, or Never.");
        }

        var book = await settings.GetAsync(ct) ?? throw new BackupException("Set up your books first.");
        book.BackupReminderDays = days;
        await settings.SaveAsync(book, ct);
        return days;
    }
}

/// <summary>"Remind me tomorrow": snoozes the Home reminder by one day.</summary>
public sealed class SnoozeBackupReminder(IBookSettingsStore settings, IClock clock)
{
    public async Task<DateTime> HandleAsync(CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct) ?? throw new BackupException("Set up your books first.");
        book.BackupRemindAfterUtc = clock.UtcNow.AddDays(1);
        await settings.SaveAsync(book, ct);
        return book.BackupRemindAfterUtc.Value;
    }
}

/// <summary>"Got it" on the second-copy tip: hides it until the backup folder changes.</summary>
public sealed class DismissSecondCopyTip(IBookSettingsStore settings)
{
    public async Task HandleAsync(string folder, CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct) ?? throw new BackupException("Set up your books first.");
        book.BackupTipDismissedForFolder = folder ?? string.Empty;
        await settings.SaveAsync(book, ct);
    }
}
