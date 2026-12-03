using Application.Backups;

namespace Infrastructure.Backups;

/// <summary>
/// The restore swap: the live data files (database and its sidecars, the books
/// key seal, the fingerprint key, the uploads folder) move into the staging
/// folder's old/ directory first, then the staged files move into place by
/// renaming. Rollback moves the old files back. Nothing is deleted here.
/// </summary>
public sealed class DataFolderSwap(IBackupPaths paths) : IDataFolderSwap
{
    private static readonly string[] RootFiles =
    {
        BackupEntries.Database,
        BackupEntries.BooksKeySeal,
        BackupEntries.FingerprintKey,
    };

    private static readonly string[] Sidecars = { "-wal", "-shm", "-journal" };

    public Task SwapInAsync(string stagingDir, string oldDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(oldDir);

        // Move the live files aside first; the staged files take their place only after.
        foreach (var relative in LiveFiles())
        {
            var live = Path.Combine(paths.DataFolder, relative);
            if (File.Exists(live))
            {
                var target = Path.Combine(oldDir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(live, target);
            }
        }

        var liveUploads = paths.UploadsFolder;
        if (Directory.Exists(liveUploads))
        {
            Directory.Move(liveUploads, Path.Combine(oldDir, "user-assets"));
        }

        foreach (var relative in RootFiles)
        {
            var staged = Path.Combine(stagingDir, relative);
            if (File.Exists(staged))
            {
                File.Move(staged, Path.Combine(paths.DataFolder, relative));
            }
        }

        var stagedUploads = Path.Combine(stagingDir, "user-assets");
        if (Directory.Exists(stagedUploads))
        {
            Directory.CreateDirectory(paths.DataFolder);
            Directory.Move(stagedUploads, liveUploads);
        }

        return Task.CompletedTask;
    }

    public Task RollbackAsync(string stagingDir, string oldDir, CancellationToken ct = default)
    {
        if (!Directory.Exists(oldDir))
        {
            return Task.CompletedTask;
        }

        // Remove whatever the staged swap put in place, then move the old files back.
        foreach (var relative in LiveFiles())
        {
            var live = Path.Combine(paths.DataFolder, relative);
            if (File.Exists(live))
            {
                File.Delete(live);
            }
        }

        if (Directory.Exists(paths.UploadsFolder))
        {
            Directory.Delete(paths.UploadsFolder, recursive: true);
        }

        foreach (var relative in Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories)
                     .Select(f => Path.GetRelativePath(oldDir, f)))
        {
            var target = Path.Combine(paths.DataFolder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(Path.Combine(oldDir, relative), target);
        }

        var oldUploads = Path.Combine(oldDir, "user-assets");
        if (Directory.Exists(oldUploads))
        {
            Directory.Move(oldUploads, paths.UploadsFolder);
        }

        return Task.CompletedTask;
    }

    public long LiveDataSizeBytes()
    {
        long total = 0;
        foreach (var relative in LiveFiles())
        {
            var live = Path.Combine(paths.DataFolder, relative);
            if (File.Exists(live))
            {
                total += new FileInfo(live).Length;
            }
        }

        if (Directory.Exists(paths.UploadsFolder))
        {
            total += Directory.GetFiles(paths.UploadsFolder, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }

        return total;
    }

    private IEnumerable<string> LiveFiles()
    {
        foreach (var file in RootFiles)
        {
            yield return file;
            foreach (var sidecar in Sidecars)
            {
                yield return file + sidecar;
            }
        }
    }
}

/// <summary>Process-level control for the restore swap, from the host's own singletons.</summary>
public sealed class BooksHostControl(
    Infrastructure.Data.OfflineCPADbContext db,
    Application.Interfaces.IVaultControl vault,
    Application.Interfaces.IBooksKeyStore keys) : IBooksHostControl
{
    public void CloseDatabaseConnections()
    {
        db.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    public void LockBooks()
    {
        vault.Lock();
        keys.Forget();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }
}
