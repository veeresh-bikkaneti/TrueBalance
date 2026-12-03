namespace Application.Backups;

/// <summary>One user-facing backup error. The message is shown on screen as-is; it never holds a path, file name or secret.</summary>
public sealed class BackupException : Exception
{
    public BackupException(string message) : base(message)
    {
    }
}

public sealed record PeriodLockInfo(string Name, DateOnly StartDate, DateOnly EndDate, bool IsLocked, DateTime? LockedAtUtc, decimal Total);

/// <summary>What one set of books holds: counts, locked periods and balances. Entry ids and document names drive the restore compare.</summary>
public sealed record BackupBooksSummary(
    int Entries,
    DateOnly? LastEntryDate,
    int Documents,
    IReadOnlyList<PeriodLockInfo> Periods,
    decimal TotalDebits,
    decimal TotalCredits,
    decimal NetIncome,
    IReadOnlyList<Guid> EntryIds,
    IReadOnlyList<string> DocumentNames);

public sealed record PeriodCompare(
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    bool LockedInCurrent,
    DateTime? LockedAtUtc,
    bool LockedInBackup,
    bool TotalsSame);

public sealed record RestoreCompare(
    int RemovedEntries,
    int RemovedDocuments,
    int ReturnedEntries,
    int ReturnedDocuments,
    IReadOnlyList<PeriodCompare> Periods);

public sealed record BackupFileInfo(
    string FileName,
    DateTime MadeAtUtc,
    long SizeBytes,
    int? EntriesUpTo,
    string CheckStatus,   // "Checked" | "Damaged" | "Not checked"
    DateTime? CheckedAtUtc,
    bool IsSafetyCopy,
    bool Usable);

public sealed record BackupStatus(
    string Folder,
    DateTime? LastBackupAtUtc,
    int ReminderDays,
    DateTime? RemindAfterUtc,
    int DaysSinceBackup,
    bool ReminderDue,
    string? LockedPeriodPending,
    bool SameVolumeAsBooks,
    bool TipDismissed,
    bool PassphraseChangedSinceBackup);

public sealed record MakeBackupResult(string FileName, long SizeBytes, int EntriesUpTo, int Documents, DateTime MadeAtUtc);

public sealed record OpenRestoreResult(
    string RestoreId,
    BackupBooksSummary Backup,
    BackupBooksSummary Current,
    RestoreCompare Compare,
    string BackupAppVersion,
    bool BroughtUpToDate,
    DateTime BackupMadeAtUtc);

public sealed record ConfirmRestoreResult(
    decimal RestoredTotalDebits,
    decimal RestoredTotalCredits,
    IReadOnlyList<PeriodLockInfo> LockedPeriods,
    string SafetyCopyFileName,
    bool BroughtUpToDate,
    string BackupAppVersion,
    DateTime BackupMadeAtUtc);

public sealed record RemovedEntryRow(DateOnly Date, Guid EntryId, string Memo, string AccountCode, decimal Debit, decimal Credit);
