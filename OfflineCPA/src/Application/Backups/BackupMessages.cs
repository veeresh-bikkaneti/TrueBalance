using System.Globalization;

namespace Application.Backups;

/// <summary>Every user-facing backup message, in one place. None holds a path, a file name or a secret.</summary>
public static class BackupMessages
{
    public const string NetworkFolder =
        "That folder is on a network. Pick a folder on this computer or a drive plugged into it. TrueBalance doesn't save backups over a network.";

    public const string InsideDataFolder =
        "That folder is inside TrueBalance's own data folder. A restore replaces that folder, so pick a folder outside it.";

    public const string FolderMissing =
        "The backup folder can't be reached. Plug the drive in or pick another folder. Your books are fine.";

    public const string FolderNotThere = "That folder doesn't exist. Create it first, then pick it again.";

    public const string FolderNotWritable = "That folder can't be written to. Pick a folder you can save files in.";

    public const string PickFolderFirst = "Pick a backup folder first.";

    public const string CheckFailedAfterWrite = "The backup couldn't be checked, so it was removed. Try another folder.";

    public static string WrongSecret(DateTime backupMadeAtUtc) =>
        $"That passphrase doesn't open this backup. Try the one your books had on {ShortDate(backupMadeAtUtc)}, or the recovery code from then.";

    public const string Damaged =
        "This backup file has been changed or is damaged. Nothing was restored. Try another backup.";

    public const string NewerVersion =
        "This backup was made by a newer TrueBalance. Update TrueBalance, then try again.";

    public static string NotEnoughSpace(long bytesNeeded) =>
        $"Not enough free space for the safety copy. Free up {FormatSize(bytesNeeded)} on this computer, then try again. Nothing was changed.";

    public const string NothingRestored = "Nothing was restored. Your books are as they were.";

    public const string TypeRestore = "Type RESTORE to turn on the replace button.";

    public const string TypeUnlock =
        "This restore would reopen a locked period. Type UNLOCK and the period names to go ahead.";

    public const string BackupFileMissing =
        "That backup file can't be reached. Plug the drive in or pick another file. Your books are fine.";

    public const string Restoring = "Restoring, try again in a moment";

    public const string RestoreExpired = "This restore offer has expired. Open the backup again.";

    public const string RollbackIncomplete =
        "TrueBalance couldn't finish putting your books back after an interrupted restore. Nothing was deleted. Close other programs and restart TrueBalance. Your safety copy is in the Safety copies folder.";

    public const string RemindersOff = "Reminders are turned off. Turn them on to get a calendar file.";

    public const string ServerDatabase =
        "Backups for a server database are made with the server's own tools.";

    public static string ShortDate(DateTime utc) => utc.ToString("MMM d", CultureInfo.InvariantCulture);

    public static string FormatSize(long bytes)
    {
        if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.#} GB";
        if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0.#} MB";
        if (bytes >= 1L << 10) return $"{bytes / (double)(1L << 10):0.#} KB";
        return $"{bytes} bytes";
    }
}
