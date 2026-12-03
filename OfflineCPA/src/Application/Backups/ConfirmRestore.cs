using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Backups;

/// <summary>
/// Restore step 2: with RESTORE typed, saves a verified safety copy of the books
/// as they are now, closes every database connection, swaps the staged files in,
/// checks the balances match, writes the audit record into the restored books and
/// locks the books. Any failure puts the old files back and changes nothing.
/// </summary>
public sealed class ConfirmRestore(
    IBackupPaths paths,
    IBackupKeys keys,
    IBooksSummaryStore summaries,
    IDataFolderSwap swap,
    IBooksHostControl hostControl,
    MakeBackup makeBackup,
    RestoreSessionStore sessions,
    IPiiMasker masker,
    IClock clock)
{
    public const string LocalUserId = "local";
    public const string RequiredConfirmation = "RESTORE";

    public async Task<ConfirmRestoreResult> HandleAsync(string restoreId, string confirmation, string? reason, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        if (!Guid.TryParseExact(restoreId, "N", out var id))
        {
            throw new BackupException(BackupMessages.RestoreExpired);
        }

        var session = sessions.Get(id, now) ?? throw new BackupException(BackupMessages.RestoreExpired);
        if (!string.Equals(confirmation, RequiredConfirmation, StringComparison.Ordinal))
        {
            throw new BackupException(BackupMessages.TypeRestore);
        }

        // Free space for the safety copy, before anything is written.
        var needed = Math.Max(swap.LiveDataSizeBytes(), 1);
        if (paths.FreeSpaceBytes(paths.DataFolder) < needed)
        {
            throw new BackupException(BackupMessages.NotEnoughSpace(needed));
        }

        // Step 1 of the swap: a verified safety copy of the books as they are now.
        string safetyFileName;
        try
        {
            var safety = await makeBackup.HandleAsync(paths.SafetyCopiesFolder, ct);
            safetyFileName = safety.FileName;
        }
        catch (BackupException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new BackupException(BackupMessages.NothingRestored);
        }

        var oldDir = Path.Combine(session.StagingDir, "old");
        try
        {
            hostControl.CloseDatabaseConnections();
            await swap.SwapInAsync(session.StagingDir, oldDir, ct);
        }
        catch (Exception)
        {
            await TryRollbackAsync(session.StagingDir, oldDir);
            throw new BackupException(BackupMessages.NothingRestored);
        }

        // Final check on the restored books, opened with the backup's own books key.
        BackupBooksSummary restored;
        try
        {
            restored = await summaries.ReadRestoredLiveAsync(session.BackupBooksKey, ct);
            if (restored.TotalDebits != session.BackupSummary.TotalDebits
                || restored.TotalCredits != session.BackupSummary.TotalCredits
                || restored.Entries != session.BackupSummary.Entries
                || restored.Documents != session.BackupSummary.Documents)
            {
                throw new BackupException(BackupMessages.NothingRestored);
            }

            var maskedReason = masker.Mask((reason ?? string.Empty).Trim());
            if (maskedReason.Length > 200)
            {
                maskedReason = maskedReason[..200];
            }

            await summaries.AppendAuditToRestoredAsync(
                session.BackupBooksKey,
                LedgerAuditRecord.For(LedgerAction.BackupRestored, LedgerAction.BackupRestored.ToEventName(),
                    LocalUserId, now, details: maskedReason),
                ct);
        }
        catch (BackupException)
        {
            await TryRollbackAsync(session.StagingDir, oldDir);
            throw;
        }
        catch (Exception)
        {
            await TryRollbackAsync(session.StagingDir, oldDir);
            throw new BackupException(BackupMessages.NothingRestored);
        }

        // The balances matched: lock the books. The owner unlocks with the backup's passphrase.
        hostControl.LockBooks();
        sessions.Remove(id);
        MakeBackup.TryDelete(session.StagingDir);

        return new ConfirmRestoreResult(
            restored.TotalDebits, restored.TotalCredits, restored.Periods,
            safetyFileName, session.BroughtUpToDate, session.BackupAppVersion, session.BackupMadeAtUtc);
    }

    private async Task TryRollbackAsync(string stagingDir, string oldDir)
    {
        try
        {
            await swap.RollbackAsync(stagingDir, oldDir, CancellationToken.None);
            MakeBackup.TryDelete(stagingDir);
        }
        catch (Exception)
        {
            // A failed rollback must never mask the original restore failure.
        }
    }
}
