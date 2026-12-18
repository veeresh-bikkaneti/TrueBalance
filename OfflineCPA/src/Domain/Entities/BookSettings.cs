namespace Domain.Entities;

/// <summary>The one record that says which chart the books use and for which tax year.</summary>
public class BookSettings
{
    public const int SingleId = 1;

    public int Id { get; set; } = SingleId;
    public string Chart { get; set; } = string.Empty;
    public int TaxYear { get; set; }

    /// <summary>The name the owner typed at setup. Empty when they left it out; shown back on the books summary.</summary>
    public string BusinessName { get; set; } = string.Empty;

    /// <summary>"cash" or "accrual". A recordkeeping label stated on reports and the CPA packet; it does not change any number.</summary>
    public string AccountingBasis { get; set; } = "cash";

    /// <summary>The folder backups are written to. Empty until the owner picks one.</summary>
    public string BackupFolder { get; set; } = string.Empty;

    /// <summary>When the last verified backup was made, UTC. Null until the first one.</summary>
    public DateTime? LastBackupAtUtc { get; set; }

    /// <summary>Days without a backup before Home reminds. 7, 14 (default), 30, or 0 for Never.</summary>
    public int BackupReminderDays { get; set; } = 14;

    /// <summary>"Remind me tomorrow" snoozes the Home reminder until this time, UTC.</summary>
    public DateTime? BackupRemindAfterUtc { get; set; }

    /// <summary>The backup folder the second-copy tip was dismissed for; shown again when the folder changes.</summary>
    public string BackupTipDismissedForFolder { get; set; } = string.Empty;

    /// <summary>When the passphrase last changed, UTC, so the Backups tab can say older backups open with the old one.</summary>
    public DateTime? LastPassphraseChangeAtUtc { get; set; }
}
