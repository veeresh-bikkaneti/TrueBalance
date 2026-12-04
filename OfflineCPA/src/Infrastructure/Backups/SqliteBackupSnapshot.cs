using Application.Backups;
using Application.Interfaces;
using Application.Uploads;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace Infrastructure.Backups;

/// <summary>
/// A consistent snapshot of the encrypted books database while the app runs,
/// taken with SQLite's online backup API (sqlite3_backup_*): the source is read
/// through its key and the pages are written into the destination, which is keyed
/// with the same books key, so the snapshot stays encrypted and a backup made
/// while entries are being posted still opens and balances.
/// [High 2/2: sqlite3_backup_init/step/finish copy a live database consistently,
/// sqlite.org/backup.html; SQLitePCL.raw exposes the API — the same raw surface
/// SqliteTempStoreInterceptor uses for sqlite3_key.]
/// </summary>
public sealed class SqliteBackupSnapshot(IBackupPaths paths, IBooksKeyStore keys) : IBackupSnapshot
{
    public Task<string> SnapshotDatabaseAsync(string stagingDir, CancellationToken ct = default)
    {
        var key = keys.GetKey() ?? throw new VaultLockedException();
        var destination = Path.Combine(stagingDir, "snapshot.db");
        try
        {
            // Pooling=false: a pooled handle would keep snapshot.db open after dispose and block the swap and cleanup.
            using var source = new SqliteConnection("Data Source=" + paths.DatabaseFile + ";Pooling=false");
            source.Open();
            ApplyKey(source, key);

            using var target = new SqliteConnection("Data Source=" + destination + ";Pooling=false");
            target.Open();
            ApplyKey(target, key);

            var backup = raw.sqlite3_backup_init(target.Handle, "main", source.Handle, "main");
            if (backup is null)
            {
                throw new BackupException("The books could not be copied for a backup. Nothing was changed.");
            }

            try
            {
                int rc;
                var attempts = 0;
                do
                {
                    rc = raw.sqlite3_backup_step(backup, -1);
                    if (rc is raw.SQLITE_BUSY or raw.SQLITE_LOCKED && ++attempts < 200)
                    {
                        Thread.Sleep(50);
                    }
                }
                while (rc is raw.SQLITE_BUSY or raw.SQLITE_LOCKED && attempts < 200);

                if (rc != raw.SQLITE_DONE)
                {
                    throw new BackupException("The books could not be copied for a backup. Nothing was changed.");
                }
            }
            finally
            {
                raw.sqlite3_backup_finish(backup);
            }

            return Task.FromResult(destination);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
        }
    }

    private static void ApplyKey(SqliteConnection connection, byte[] key)
    {
        if (raw.sqlite3_key(connection.Handle, key) != raw.SQLITE_OK)
        {
            throw new VaultException("The books database key was rejected.");
        }
    }
}
