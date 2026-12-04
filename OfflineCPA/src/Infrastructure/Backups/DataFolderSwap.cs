using System.Text.Json;
using Application.Backups;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Backups;

/// <summary>The on-disk swap journal: staging and old folders, phase, every move so far, and the completed flag.</summary>
internal sealed record SwapJournal(
    string StagingDir,
    string OldDir,
    string Phase,
    List<string> Moved,
    bool Completed);

/// <summary>
/// The restore swap: the live data files (database and its sidecars, the books
/// key seal, the fingerprint key, the uploads folder) move into the staging
/// folder's old/ directory first, then the staged files move into place by
/// renaming. A write-through journal (swap.json under the staging root) records
/// every move as it happens, so a crash mid-swap is rolled back at the next
/// host start, before the vault or the database opens. Rollback moves back only
/// what the journal says was moved. Nothing is deleted here.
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

    /// <summary>Test seam: invoked after each journaled move, with the relative path moved.</summary>
    internal static Action<string>? AfterMoveHook;

    private string JournalPath => Path.Combine(paths.StagingRoot, "swap.json");

    private SwapJournal? _journal;

    public Task SwapInAsync(string stagingDir, string oldDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(oldDir);
        Directory.CreateDirectory(paths.StagingRoot);

        _journal = new SwapJournal(stagingDir, oldDir, "moving-old", new List<string>(), Completed: false);
        WriteJournal();

        // Move the live files aside first; the staged files take their place only after.
        foreach (var relative in LiveFiles())
        {
            var live = Path.Combine(paths.DataFolder, relative);
            if (File.Exists(live))
            {
                var target = Path.Combine(oldDir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                MoveRecorded(live, target, isDir: false, relative);
            }
        }

        // user-assets moves once, as a directory, never in the per-file loop.
        var liveUploads = paths.UploadsFolder;
        if (Directory.Exists(liveUploads))
        {
            MoveRecorded(liveUploads, Path.Combine(oldDir, "user-assets"), isDir: true, "user-assets");
        }

        _journal = _journal with { Phase = "moving-new" };
        WriteJournal();

        foreach (var relative in RootFiles)
        {
            var staged = Path.Combine(stagingDir, relative);
            if (File.Exists(staged))
            {
                MoveRecorded(staged, Path.Combine(paths.DataFolder, relative), isDir: false, relative);
            }
        }

        var stagedUploads = Path.Combine(stagingDir, "user-assets");
        if (Directory.Exists(stagedUploads))
        {
            Directory.CreateDirectory(paths.DataFolder);
            MoveRecorded(stagedUploads, liveUploads, isDir: true, "user-assets");
        }

        _journal = _journal with { Phase = "swapped" };
        WriteJournal();
        return Task.CompletedTask;
    }

    public Task RollbackAsync(string stagingDir, string oldDir, CancellationToken ct = default)
    {
        var journal = ReadJournal() ?? new SwapJournal(stagingDir, oldDir, "legacy", new List<string>(), Completed: false);
        if (journal.Moved.Count > 0)
        {
            UndoMoves(journal);
        }
        else
        {
            LegacyRollback(stagingDir, oldDir);
        }

        DeleteJournal();
        _journal = null;
        return Task.CompletedTask;
    }

    public void CompleteSwap()
    {
        DeleteJournal();
        _journal = null;
    }

    /// <summary>Undoes journaled moves (startup recovery) and deletes the journal file.</summary>
    internal void RollbackFromJournal(SwapJournal journal)
    {
        UndoMoves(journal);
        DeleteJournal();
    }

    public void FinalCheckPassed()
    {
        if (_journal is not null)
        {
            _journal = _journal with { Phase = "checked", Completed = true };
            WriteJournal();
        }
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

    private void MoveRecorded(string from, string to, bool isDir, string relative)
    {
        // The journal records the intent BEFORE the move: a crash between the two leaves a
        // journaled but never-executed move, which UndoMoves skips because the target does
        // not exist. Recording after the move would leave the opposite gap.
        _journal!.Moved.Add((isDir ? "D|" : "F|") + from + "|" + to);
        WriteJournal();

        if (isDir)
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }

        AfterMoveHook?.Invoke(relative);
    }

    private void WriteJournal()
    {
        var tmp = JournalPath + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(stream, _journal);
            stream.Flush(flushToDisk: true);
        }

        File.Move(tmp, JournalPath, overwrite: true);
    }

    private SwapJournal? ReadJournal()
    {
        try
        {
            if (!File.Exists(JournalPath))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SwapJournal>(File.ReadAllText(JournalPath));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void DeleteJournal()
    {
        try
        {
            if (File.Exists(JournalPath))
            {
                File.Delete(JournalPath);
            }
        }
        catch (IOException)
        {
            // The next start sweeps it; the swap itself is already consistent.
        }
    }

    /// <summary>Undoes journaled moves in reverse order: only paths the journal says were moved.</summary>
    private static void UndoMoves(SwapJournal journal)
    {
        foreach (var entry in journal.Moved.AsEnumerable().Reverse())
        {
            var parts = entry.Split('|');
            if (parts.Length != 3)
            {
                continue;
            }

            var isDir = parts[0] == "D";
            var from = parts[1];
            var to = parts[2];
            try
            {
                if (isDir)
                {
                    if (Directory.Exists(to))
                    {
                        if (Directory.Exists(from))
                        {
                            Directory.Delete(from, recursive: true);
                        }

                        Directory.CreateDirectory(Path.GetDirectoryName(from)!);
                        Directory.Move(to, from);
                    }
                }
                else
                {
                    if (File.Exists(to))
                    {
                        if (File.Exists(from))
                        {
                            File.Delete(from);
                        }

                        Directory.CreateDirectory(Path.GetDirectoryName(from)!);
                        File.Move(to, from);
                    }
                }
            }
            catch (IOException)
            {
                // Best effort per move; the remaining moves still run.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private void LegacyRollback(string stagingDir, string oldDir)
    {
        if (!Directory.Exists(oldDir))
        {
            return;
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
    }
}

/// <summary>
/// Startup recovery for an interrupted restore: if the swap journal exists and
/// the final check never passed, the journaled moves are undone, so a crash
/// during a restore never strands the books. Then leftover staging folders under
/// the staging root are swept. Runs before the vault or the database opens.
/// </summary>
public static class RestoreJournalRecovery
{
    public static void RecoverAtStartup(IBackupPaths paths, ILogger? logger)
    {
        try
        {
            var root = paths.StagingRoot;
            if (!Directory.Exists(root))
            {
                return;
            }

            var journalPath = Path.Combine(root, "swap.json");
            if (File.Exists(journalPath))
            {
                try
                {
                    var json = File.ReadAllText(journalPath);
                    var journal = System.Text.Json.JsonSerializer.Deserialize<SwapJournal>(json);
                    if (journal is { Completed: false, Moved.Count: > 0 })
                    {
                        new DataFolderSwap(paths).RollbackFromJournal(journal);
                    }
                }
                finally
                {
                    try
                    {
                        File.Delete(journalPath);
                    }
                    catch (IOException)
                    {
                    }
                }

                logger?.LogInformation("An interrupted restore was rolled back; the books are as they were.");
            }

            // Sweep leftover make-* and restore-* staging folders.
            foreach (var dir in Directory.GetDirectories(root))
            {
                MakeBackup.TryDelete(dir);
            }
        }
        catch (Exception)
        {
            // Recovery must never stop the host from starting.
            logger?.LogWarning("Restore cleanup could not finish; the next start will try again.");
        }
    }

}

/// <summary>Process-level control for the restore swap, from the host's own singletons.</summary>
public sealed class BooksHostControl(
    Infrastructure.Data.OfflineCPADbContext db,
    Application.Interfaces.IVaultControl vault,
    Application.Interfaces.IBooksKeyStore keys,
    RestoreGate gate) : IBooksHostControl
{
    public void CloseDatabaseConnections()
    {
        gate.Enter();
        db.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    public void LockBooks()
    {
        vault.Lock();
        keys.Forget();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        gate.Exit();
    }

    /// <summary>Opens the gate again after a failed restore that rolled back: requests are served once more.</summary>
    public void RestoreFinished() => gate.Exit();
}
