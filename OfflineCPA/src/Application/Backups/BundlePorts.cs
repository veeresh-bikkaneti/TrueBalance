namespace Application.Backups;

/// <summary>One file going into a backup bundle, by its fixed relative entry name and its absolute source path.</summary>
public sealed record BackupEntrySource(string Name, string AbsolutePath);

/// <summary>The plain header of a backup file. Nothing in it is personal: format, schema, time, version, salt, key slots.</summary>
public sealed record BackupHeader(ushort Version, string SchemaId, DateTime MadeAtUtc, string AppVersion, byte[] HkdfSalt, byte[] VaultSlots);

public sealed record VerifiedEntry(string Name, long Length);

public sealed record VerifiedBackup(BackupHeader Header, IReadOnlyList<VerifiedEntry> Entries, long TotalPlainBytes);

public enum BackupFormatErrorKind
{
    /// <summary>Unreadable, tampered, cut or appended: the damaged message.</summary>
    Damaged,
    /// <summary>A newer format version or newer app: the newer-TrueBalance message.</summary>
    NewerVersion
}

/// <summary>A bundle could not be read. The kind picks the user-facing message; the text never holds a path or secret.</summary>
public sealed class BackupFormatException : Exception
{
    public BackupFormatErrorKind Kind { get; }

    public BackupFormatException(BackupFormatErrorKind kind, string message) : base(message) => Kind = kind;
}

/// <summary>Writes one sealed backup file: temporary name, write-through, flush to the device, rename, then verify afresh.</summary>
public interface IBackupBundleWriter
{
    /// <summary>Writes and renames the file, then opens it afresh and verifies every chunk. A failed check deletes the file and throws.</summary>
    Task<VerifiedBackup> WriteAndVerifyAsync(
        string folder,
        string fileName,
        IReadOnlyList<BackupEntrySource> entries,
        string schemaId,
        DateTime madeAtUtc,
        string appVersion,
        byte[] vaultSlots,
        byte[] dataKey,
        CancellationToken ct = default);
}

/// <summary>Reads and verifies backup files from the drive with a fresh handle, and extracts a verified one into staging.</summary>
public interface IBackupBundleReader
{
    /// <summary>Reads only the plain header. Throws <see cref="BackupFormatException"/> on unreadable or newer files.</summary>
    Task<BackupHeader> ReadHeaderAsync(string path, CancellationToken ct = default);

    /// <summary>Verifies every chunk and lists every entry without extracting anything. Throws on any tamper.</summary>
    Task<VerifiedBackup> VerifyAsync(string path, byte[] dataKey, CancellationToken ct = default);

    /// <summary>Second pass over a verified file: extracts entries into the staging folder, allowed names only.</summary>
    Task ExtractToAsync(string path, byte[] dataKey, string stagingDir, CancellationToken ct = default);
}

/// <summary>Swaps the data folder's files with a staged restore copy, keeping the old files until the swap is done.</summary>
public interface IDataFolderSwap
{
    /// <summary>Moves the live files into <paramref name="oldDir"/>, then the staged files into place.</summary>
    Task SwapInAsync(string stagingDir, string oldDir, CancellationToken ct = default);

    /// <summary>
    /// Puts the old files back. Called on every failure before the final check passes.
    /// Returns true when every journaled move came back (or the journal said the restore was
    /// kept); false when a move-back failed, in which case the journal is rewritten with phase
    /// rollback-incomplete and the remaining moves, and nothing is deleted.
    /// </summary>
    Task<bool> RollbackAsync(string stagingDir, string oldDir, CancellationToken ct = default);

    /// <summary>Total size of the live data files a safety copy would need room for.</summary>
    long LiveDataSizeBytes();

    /// <summary>Marks the journal final-check-passed, so a crash after this point keeps the restored books.</summary>
    void FinalCheckPassed();

    /// <summary>Deletes the swap journal. Called only after the final check on the restored books passes.</summary>
    void CompleteSwap();
}
