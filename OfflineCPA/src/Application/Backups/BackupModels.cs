namespace Application.Backups;

/// <summary>One user-facing backup error. The message is shown on screen as-is; it never holds a path, file name or secret.</summary>
public class BackupException : Exception
{
    public BackupException(string message) : base(message)
    {
    }

    /// <summary>The message stays the safe screen text. The inner failure is for the test and the debugger, never the screen.</summary>
    public BackupException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>A conflict the screen must show as its own state (HTTP 409): the restore needs a second typed confirm.</summary>
public sealed class BackupConflictException : BackupException
{
    public BackupConflictException(string message) : base(message)
    {
    }
}

public sealed record PeriodLockInfo(string Name, DateOnly StartDate, DateOnly EndDate, bool IsLocked, DateTime? LockedAtUtc, decimal Total, Guid PeriodId = default);

public sealed record AccountBalanceInfo(string Code, string Name, decimal Balance);

public sealed record EntryDateInfo(Guid EntryId, DateOnly Date);

public sealed record PeriodAccountInfo(Guid PeriodId, Guid AccountId, decimal DebitTotal);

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
    IReadOnlyList<string> DocumentNames,
    int Trips = 0,
    int Expenses = 0,
    int Vendors = 0,
    int PaymentLinks = 0,
    int PaperRecords = 0,
    int Accounts = 0,
    DateTime? LastAuditAtUtc = null,
    IReadOnlyList<AccountBalanceInfo>? AccountBalances = null,
    IReadOnlyList<EntryDateInfo>? EntryDates = null,
    IReadOnlyList<PeriodAccountInfo>? PeriodAccounts = null);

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
    IReadOnlyList<PeriodCompare> Periods,
    int RemovedTrips = 0,
    int RemovedExpenses = 0,
    int RemovedVendors = 0,
    int RemovedPaymentLinks = 0,
    int RemovedPaperRecords = 0,
    int RemovedAccounts = 0,
    bool TouchesLockedPeriods = false,
    IReadOnlyList<string>? LockedPeriodsToReopen = null);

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
    DateTime BackupMadeAtUtc,
    bool NoBooksYet);

public sealed record ConfirmRestoreResult(
    decimal RestoredTotalDebits,
    decimal RestoredTotalCredits,
    IReadOnlyList<PeriodLockInfo> LockedPeriods,
    string SafetyCopyFileName,
    bool BroughtUpToDate,
    string BackupAppVersion,
    DateTime BackupMadeAtUtc,
    decimal RestoredDebitBalances = 0m,
    decimal RestoredCreditBalances = 0m,
    decimal RestoredNetIncome = 0m,
    bool ReopenedLockedPeriods = false,
    IReadOnlyList<string>? ReopenedPeriodNames = null,
    bool NoBooksYet = false);

public sealed record RemovedEntryRow(
    DateOnly Date,
    Guid EntryId,
    string Memo,
    string AccountCode,
    string AccountName,
    string Status,
    Guid? ReversesEntryId,
    Guid? ReversedByEntryId,
    decimal Debit,
    decimal Credit);
