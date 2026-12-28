using Domain.Entities;
using Domain.Enums;

namespace Application.Backups;

/// <summary>Every path the backup feature needs, resolved through the host's own abstractions. Never a hard-coded OS path.</summary>
public interface IBackupPaths
{
    string DataFolder { get; }
    string DatabaseFile { get; }
    string BooksKeyVaultFile { get; }
    string FingerprintKeyFile { get; }
    string UploadsFolder { get; }
    string VaultSettingsFile { get; }
    string SafetyCopiesFolder { get; }
    string StagingRoot { get; }
    string BackupIndexFile { get; }
    string AppVersion { get; }
    bool IsInsideDataFolder(string path);
    bool IsNetworkPath(string path);
    bool FolderExistsAndWritable(string path);
    long FreeSpaceBytes(string path);
    string? VolumeRoot(string path);
    int CountSealedDocuments(string uploadsFolder);
    IReadOnlyList<string> ListSealedDocumentNames(string uploadsFolder);
}

/// <summary>Key access: the in-memory data key while unlocked, and opening a backup's own key-slot block.</summary>
public interface IBackupKeys
{
    /// <summary>The vault's data key. Throws the vault-locked error while the books are locked.</summary>
    byte[] GetDataKey();

    /// <summary>Opens the data key from a backup's vault.json bytes with the passphrase or the recovery code from then.</summary>
    byte[] OpenKeySlots(byte[] vaultJson, string secret, bool recovery);

    /// <summary>Opens the books key sealed with a given data key (a backup's bookskey.vault entry).</summary>
    byte[] OpenBooksKeySeal(byte[] dataKey, byte[] sealedBytes);

    /// <summary>Seals bytes with the backup's data key under a purpose label.</summary>
    byte[] SealWithDataKey(byte[] dataKey, string purpose, byte[] plain);

    /// <summary>Opens bytes sealed with the backup's data key under a purpose label.</summary>
    byte[] OpenWithDataKey(byte[] dataKey, string purpose, byte[] sealedBytes);
}

/// <summary>Purpose labels for data-key seals inside a backup. No stored document can collide with these names.</summary>
public static class BackupKeyPurposes
{
    public const string FingerprintKey = "backup:fingerprint-key";
}

/// <summary>Takes a consistent, still-encrypted snapshot of the live database file.</summary>
public interface IBackupSnapshot
{
    /// <summary>Writes the snapshot into a new file under <paramref name="stagingDir"/> and returns its path.</summary>
    Task<string> SnapshotDatabaseAsync(string stagingDir, CancellationToken ct = default);
}

/// <summary>Reads and migrates a staged copy of the books, and reads the live books' summary. No network, no AI.</summary>
public interface IBooksSummaryStore
{
    string LatestSchemaId();
    IReadOnlyList<string> KnownSchemaIds();
    /// <summary>Migrates the staged books and runs the same chart catch-up as opening books does.</summary>
    Task BringStagedUpToDateAsync(string stagedRoot, byte[] booksKey, CancellationToken ct = default);
    Task<BackupBooksSummary> ReadStagedSummaryAsync(string stagedRoot, byte[] booksKey, CancellationToken ct = default);
    Task<BackupBooksSummary> ReadLiveSummaryAsync(CancellationToken ct = default);
    Task<BackupBooksSummary> ReadRestoredLiveAsync(byte[] booksKey, CancellationToken ct = default);
    Task AppendAuditToRestoredAsync(byte[] booksKey, LedgerAuditRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<RemovedEntryRow>> ReadRemovedEntriesAsync(IReadOnlySet<Guid> removedIds, CancellationToken ct = default);

    /// <summary>Live audit rows newer than the backup's newest row, in order, copied as they are (ids and times). Read before the swap.</summary>
    Task<IReadOnlyList<LedgerAuditRecord>> ReadLiveAuditNewerThanAsync(DateTime? newestUtc, CancellationToken ct = default);

    /// <summary>Appends copied audit rows into the restored database, in order, before the BackupRestored row.</summary>
    Task AppendAuditRowsToRestoredAsync(byte[] booksKey, IReadOnlyList<LedgerAuditRecord> rows, CancellationToken ct = default);

    /// <summary>Clears the restored books' saved backup folder when that folder does not exist on this computer.</summary>
    Task ClearMissingBackupFolderAsync(byte[] booksKey, CancellationToken ct = default);
}

/// <summary>The small local index of files this app made and checked, kept beside the data folder's root. Never a log.</summary>
public sealed record BackupIndexEntry(int EntriesUpTo, int Documents, DateTime CheckedAtUtc, bool Damaged);

public interface IBackupIndexStore
{
    /// <summary>Keyed by the backup file's full path; the path never leaves this machine.</summary>
    Task<IReadOnlyDictionary<string, BackupIndexEntry>> LoadAsync(CancellationToken ct = default);
    Task RecordCheckedAsync(string fullPath, int entriesUpTo, int documents, DateTime checkedAtUtc, CancellationToken ct = default);
    Task RecordDamagedAsync(string fullPath, CancellationToken ct = default);
}

/// <summary>Process-level control for the restore swap: close database connections and lock the books.</summary>
public interface IBooksHostControl
{
    void CloseDatabaseConnections();
    void LockBooks();

    /// <summary>Opens the request gate again after a restore that rolled back.</summary>
    void RestoreFinished();
}

/// <summary>One open restore offer. Lives in memory only, expires, and holds the backup's keys until confirmed or dropped.</summary>
public sealed record RestoreSession(
    Guid Id,
    DateTime ExpiresAtUtc,
    string StagingDir,
    byte[] BackupDataKey,
    byte[] BackupBooksKey,
    BackupBooksSummary BackupSummary,
    RestoreCompare Compare,
    string BackupAppVersion,
    bool BroughtUpToDate,
    DateTime BackupMadeAtUtc,
    string SchemaId,
    IReadOnlyList<string> LockedPeriodsToReopen,
    bool NoBooksYet);

/// <summary>In-memory store of open restore offers, short-lived. Registered as a singleton by the endpoint module.</summary>
public sealed class RestoreSessionStore(IBackupPaths? backupPaths = null)
{
    private readonly Dictionary<Guid, RestoreSession> _sessions = new();
    private readonly object _gate = new();

    public RestoreSession Create(RestoreSession session)
    {
        lock (_gate)
        {
            // Drop expired offers and zero their keys.
            foreach (var stale in _sessions.Values.Where(s => s.ExpiresAtUtc < DateTime.UtcNow).ToList())
            {
                ZeroKeys(stale);
                _sessions.Remove(stale.Id);
            }

            _sessions[session.Id] = session;
            return session;
        }
    }

    public RestoreSession? Get(Guid id, DateTime nowUtc)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(id, out var session))
            {
                return null;
            }

            if (session.ExpiresAtUtc < nowUtc)
            {
                ZeroKeys(session);
                _sessions.Remove(id);
                return null;
            }

            return session;
        }
    }

    public void Remove(Guid id)
    {
        lock (_gate)
        {
            if (_sessions.Remove(id, out var session))
            {
                ZeroKeys(session);
            }
        }
    }

    private void ZeroKeys(RestoreSession session)
    {
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(session.BackupDataKey);
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(session.BackupBooksKey);
        // An expired or cancelled offer leaves no staging folder behind.
        if (backupPaths is not null)
        {
            MakeBackup.TryDelete(session.StagingDir);
        }
    }
}



/// <summary>The host's own fingerprint key store, used by backups: read the raw key, and write it back locked to this host and user.</summary>
public interface IFingerprintKeyStore
{
    /// <summary>Reads the raw fingerprint key through the host's store. Fails closed when the file is unreadable.</summary>
    byte[] ReadRaw();

    /// <summary>Writes the raw key through the host's store, so on desktop it is locked to the current Windows user again.</summary>
    void WriteRaw(byte[] key);
}

/// <summary>Process-wide gate while a restore swap runs: new requests are refused and background book work pauses.</summary>
public sealed class RestoreGate
{
    private int _active;

    public bool Active => _active != 0;

    public void Enter() => Interlocked.Increment(ref _active);

    public void Exit() => Interlocked.Decrement(ref _active);
}
