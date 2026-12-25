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

    /// <summary>Journal phase while a roll back could not finish: only the moves still to undo remain.</summary>
    internal const string PhaseRollbackIncomplete = "rollback-incomplete";

    /// <summary>Test seam: invoked after each journaled move, with the relative path moved.</summary>
    internal static Action<string>? AfterMoveHook;

    /// <summary>Test seam: invoked before each move-back during a roll back, with the live path being restored.</summary>
    internal static Action<string>? UndoMoveHook;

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

    public Task<bool> RollbackAsync(string stagingDir, string oldDir, CancellationToken ct = default)
    {
        var journal = ReadJournal();

        if (journal is { Completed: true })
        {
            // The final check passed and the history is written: the restored books are kept.
            DeleteJournal();
            _journal = null;
            return Task.FromResult(true);
        }

        if (journal is { Moved.Count: > 0 })
        {
            var failed = UndoMoves(journal);
            if (failed.Count > 0)
            {
                // Keep only the moves still to undo, in their original journal order: the next
                // start undoes them in reverse again, so the pair (staged->live, live->old) of a
                // file comes apart in the right sequence. Nothing is deleted meanwhile.
                _journal = journal with { Phase = PhaseRollbackIncomplete, Moved = failed };
                WriteJournal();
                _journal = null;
                return Task.FromResult(false);
            }
        }
        else
        {
            LegacyRollback(stagingDir, oldDir);
        }

        DeleteJournal();
        _journal = null;
        return Task.FromResult(true);
    }

    public void CompleteSwap()
    {
        DeleteJournal();
        _journal = null;
    }

    /// <summary>
    /// Undoes journaled moves (startup recovery). Deletes the journal only when every move came
    /// back; otherwise rewrites it with phase rollback-incomplete and only the moves still to
    /// undo, and returns false so the caller keeps every staging folder.
    /// </summary>
    internal bool RollbackFromJournal(SwapJournal journal)
    {
        if (journal.Completed)
        {
            DeleteJournal();
            return true;
        }

        var failed = UndoMoves(journal);
        if (failed.Count > 0)
        {
            _journal = journal with { Phase = PhaseRollbackIncomplete, Moved = failed };
            WriteJournal();
            _journal = null;
            return false;
        }

        DeleteJournal();
        return true;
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
            total += SizeOrZero(live);
        }

        if (Directory.Exists(paths.UploadsFolder))
        {
            total += Directory.GetFiles(paths.UploadsFolder, "*", SearchOption.AllDirectories)
                .Sum(SizeOrZero);
        }

        return total;
    }

    // A SQLite -wal file can disappear between listing the folder and reading its size (the last
    // connection closed and checkpointed). A file that is gone has no bytes.
    private static long SizeOrZero(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (FileNotFoundException)
        {
            return 0;
        }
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

    // BG-285: each state is appended as its own line and the last whole line wins. Renaming a fresh file
    // over the journal fails on Windows while a scanner or indexer has the journal open.
    private void WriteJournal()
    {
        using var stream = new FileStream(JournalPath, FileMode.Append, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.WriteThrough);
        stream.WriteByte((byte)'\n'); // keeps a line torn by a crash apart from this one
        JsonSerializer.Serialize(stream, _journal);
        stream.Flush(flushToDisk: true);
    }

    private SwapJournal? ReadJournal() => ReadJournalFile(JournalPath);

    internal static SwapJournal? ReadJournalFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            foreach (var line in File.ReadAllLines(path).Reverse())
            {
                try
                {
                    if (JsonSerializer.Deserialize<SwapJournal>(line) is { } journal)
                    {
                        return journal;
                    }
                }
                catch (JsonException)
                {
                    // A torn line: the one before it is the last state that was fully written.
                }
            }

            return null;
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

    /// <summary>
    /// Undoes journaled moves in reverse order: only paths the journal says were moved. A move
    /// that fails (a scanner or indexer holding the file, for a moment) is collected and the rest
    /// still run; the caller gets the failed moves back in their original journal order, so a
    /// rewrite keeps the undo sequence intact and nothing is deleted while they remain.
    /// </summary>
    private static List<string> UndoMoves(SwapJournal journal)
    {
        var failed = new List<string>();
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
                UndoMoveHook?.Invoke(from);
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
                failed.Add(entry);
            }
            catch (UnauthorizedAccessException)
            {
                failed.Add(entry);
            }
        }

        // Collected in undo (reverse) order; the journal stores them in their original order.
        failed.Reverse();
        return failed;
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
/// during a restore never strands the books. A roll back that cannot finish
/// (a file held by another program) rewrites the journal with phase
/// rollback-incomplete and keeps every staging folder; the next start tries
/// again, and until then the vault status reports the state and setup is
/// refused. Then leftover staging folders under the staging root are swept,
/// except the ones a remaining journal names. Runs before the vault or the
/// database opens.
/// </summary>
public static class RestoreJournalRecovery
{
    /// <summary>True while a journal with phase rollback-incomplete exists: an interrupted restore's roll back has not finished.</summary>
    public static bool HasIncompleteRollback(IBackupPaths paths)
    {
        var journal = ReadJournal(paths);
        return journal is { Completed: false, Phase: DataFolderSwap.PhaseRollbackIncomplete };
    }

    public static void RecoverAtStartup(IBackupPaths paths, ILogger? logger)
    {
        try
        {
            var root = paths.StagingRoot;
            if (!Directory.Exists(root))
            {
                return;
            }

            SwapJournal? remaining = null;
            var journalPath = Path.Combine(root, "swap.json");
            if (File.Exists(journalPath))
            {
                var journal = ReadJournal(paths);
                if (journal is { Completed: true })
                {
                    // The final check passed and the history is written: the restored books are kept.
                    TryDeleteFile(journalPath);
                    logger?.LogInformation("An interrupted restore was kept; the restored books hold the full history.");
                }
                else if (journal is { Moved.Count: > 0 })
                {
                    bool complete;
                    try
                    {
                        complete = new DataFolderSwap(paths).RollbackFromJournal(journal);
                    }
                    catch (Exception)
                    {
                        // The roll back itself failed: leave the journal and every staging folder.
                        complete = false;
                        remaining = journal;
                    }

                    if (complete)
                    {
                        logger?.LogInformation("An interrupted restore was rolled back; the books are as they were.");
                    }
                    else
                    {
                        remaining = ReadJournal(paths) ?? journal;
                        logger?.LogWarning("An interrupted restore could not be fully rolled back yet; nothing was deleted and the next start will try again.");
                    }
                }
                else
                {
                    TryDeleteFile(journalPath);
                }
            }

            // Sweep leftover make-* and restore-* staging folders, except any folder a remaining journal names.
            foreach (var dir in Directory.GetDirectories(root))
            {
                if (remaining is not null && PathsEqual(dir, remaining.StagingDir))
                {
                    continue;
                }

                MakeBackup.TryDelete(dir);
            }
        }
        catch (Exception)
        {
            // Recovery must never stop the host from starting.
            logger?.LogWarning("Restore cleanup could not finish; the next start will try again.");
        }
    }

    private static SwapJournal? ReadJournal(IBackupPaths paths)
    {
        try
        {
            var journalPath = Path.Combine(paths.StagingRoot, "swap.json");
            if (!File.Exists(journalPath))
            {
                return null;
            }

            return DataFolderSwap.ReadJournalFile(journalPath);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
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
