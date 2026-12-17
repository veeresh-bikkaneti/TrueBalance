using System.Globalization;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Backups;

/// <summary>
/// Restore step 2: with RESTORE typed (and, when the restore would reopen a
/// locked period, with UNLOCK and the period names typed too), saves a
/// verified safety copy of the books as they are now, closes every database
/// connection behind one host-level gate, swaps the staged files in, checks
/// the per-account balances match, appends the change history written after
/// the backup into the restored books, writes the audit record and locks the
/// books. Any failure puts the old files back and changes nothing. When no
/// vault exists yet (a new computer), there is nothing to replace: no safety
/// copy and no typed RESTORE, and the server checks that here, not only in
/// the UI.
/// </summary>
public sealed class ConfirmRestore(
    IBackupPaths paths,
    IBackupKeys keys,
    IBooksSummaryStore summaries,
    IDataFolderSwap swap,
    IBooksHostControl hostControl,
    IVaultControl vault,
    IFingerprintKeyStore fingerprintKeys,
    MakeBackup makeBackup,
    RestoreSessionStore sessions,
    IPiiMasker masker,
    IClock clock)
{
    public const string LocalUserId = "local";
    public const string RequiredConfirmation = "RESTORE";

    /// <summary>Test seam: invoked after the per-account final check passes, before the history is appended.</summary>
    internal static Action? AfterSummariesMatchHook;

    /// <summary>Test seam: invoked after the journal is marked kept, before the swap completes.</summary>
    internal static Action? AfterFinalCheckPassedHook;

    /// <summary>The second typed confirm when the restore would reopen locked periods: UNLOCK plus the period names.</summary>
    public static string ExpectedUnlock(IReadOnlyList<string> periodNames) =>
        "UNLOCK " + string.Join(", ", periodNames);

    public async Task<ConfirmRestoreResult> HandleAsync(string restoreId, string confirmation, string? unlockConfirmation, string? reason, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        if (!Guid.TryParseExact(restoreId, "N", out var id))
        {
            throw new BackupException(BackupMessages.RestoreExpired);
        }

        var session = sessions.Get(id, now) ?? throw new BackupException(BackupMessages.RestoreExpired);

        // Checked on the server: the no-books path is reached only while no vault exists.
        var noBooksYet = !vault.Created;

        if (!noBooksYet)
        {
            if (!string.Equals(confirmation, RequiredConfirmation, StringComparison.Ordinal))
            {
                throw new BackupException(BackupMessages.TypeRestore);
            }

            var reopen = session.LockedPeriodsToReopen;
            if (reopen.Count > 0
                && !string.Equals(unlockConfirmation, ExpectedUnlock(reopen), StringComparison.Ordinal))
            {
                throw new BackupConflictException(BackupMessages.TypeUnlock);
            }
        }

        if (noBooksYet)
        {
            // A new-computer restore still needs room for the staged files, checked before the swap.
            long stagedBytes = 0;
            foreach (var file in Directory.GetFiles(session.StagingDir, "*", SearchOption.AllDirectories))
            {
                stagedBytes += new FileInfo(file).Length;
            }

            if (paths.FreeSpaceBytes(paths.DataFolder) < stagedBytes)
            {
                throw new BackupException(BackupMessages.NotEnoughSpace(stagedBytes));
            }
        }

        // The change history written after the backup is read before the swap, while the live books are still there.
        IReadOnlyList<LedgerAuditRecord> liveAuditAfterBackup = Array.Empty<LedgerAuditRecord>();
        if (!noBooksYet)
        {
            liveAuditAfterBackup = await summaries.ReadLiveAuditNewerThanAsync(session.BackupSummary.LastAuditAtUtc, ct);
        }

        string safetyFileName = string.Empty;
        if (!noBooksYet)
        {
            // Free space for the safety copy, before anything is written.
            var needed = Math.Max(swap.LiveDataSizeBytes(), 1);
            if (paths.FreeSpaceBytes(paths.DataFolder) < needed)
            {
                throw new BackupException(BackupMessages.NotEnoughSpace(needed));
            }

            // Step 1 of the swap: a verified safety copy of the books as they are now.
            try
            {
                var safety = await makeBackup.HandleAsync(paths.SafetyCopiesFolder, ct);
                safetyFileName = safety.FileName;
            }
            catch (BackupException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new BackupException(BackupMessages.NothingRestored, ex);
            }
        }

        var oldDir = Path.Combine(session.StagingDir, "old");
        try
        {
            hostControl.CloseDatabaseConnections();
            await swap.SwapInAsync(session.StagingDir, oldDir, ct);
            if (!File.Exists(paths.FingerprintKeyFile))
            {
                // The backup carries the key sealed; write it through this host's own store.
                // A pre-fix backup swapped the raw entry into place, so the file exists already.
                RestoreFingerprintKey(session);
                if (!File.Exists(paths.FingerprintKeyFile))
                {
                    throw new InvalidOperationException("The backup holds no fingerprint key.");
                }
            }
        }
        catch (Exception ex)
        {
            await TryRollbackAsync(session.StagingDir, oldDir);
            throw new BackupException(BackupMessages.NothingRestored, ex);
        }

        // Final check on the restored books, opened with the backup's own books key:
        // the whole per-account map plus net income must match, not just the grand totals.
        // Assigned once the per-account check passes; every path after the try either rethrows or has it.
        BackupBooksSummary restored = null!;
        var kept = false;
        try
        {
            restored = await summaries.ReadRestoredLiveAsync(session.BackupBooksKey, ct);
            if (!SummariesMatch(restored, session.BackupSummary))
            {
                throw new BackupException(BackupMessages.NothingRestored);
            }

            AfterSummariesMatchHook?.Invoke();

            // The final check passed and the backup's fingerprint key is in place: the running
            // masker reads the key file again, so tokens match the restored books with no restart.
            masker.Reload();

            var maskedReason = masker.Mask((reason ?? string.Empty).Trim());
            if (maskedReason.Length > 200)
            {
                maskedReason = maskedReason[..200];
            }

            var details = $"Restored backup from {session.BackupMadeAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC";
            if (maskedReason.Length > 0)
            {
                details += $". Reason: {maskedReason}";
            }

            var reopened = session.LockedPeriodsToReopen;
            if (reopened.Count > 0)
            {
                details += $". Reopened: {string.Join(", ", reopened)}";
            }

            // Keep the history: the rows written after the backup are appended as they are, then the restore row.
            await summaries.AppendAuditRowsToRestoredAsync(session.BackupBooksKey, liveAuditAfterBackup, ct);
            await summaries.AppendAuditToRestoredAsync(
                session.BackupBooksKey,
                LedgerAuditRecord.For(LedgerAction.BackupRestored, LedgerAction.BackupRestored.ToEventName(),
                    LocalUserId, now, details: details),
                ct);

            await summaries.ClearMissingBackupFolderAsync(session.BackupBooksKey, ct);

            // The journal says "kept" only now that the history is written: a crash before this
            // point rolls the whole restore back at the next start; a crash after it keeps the
            // restored books with the full history.
            swap.FinalCheckPassed();
            kept = true;

            AfterFinalCheckPassedHook?.Invoke();

            swap.CompleteSwap();
        }
        catch (Exception) when (kept)
        {
            // The final check passed and the post-backup history is written: the restored books stay.
            try
            {
                swap.CompleteSwap();
            }
            catch (Exception)
            {
                // The journal still says kept; the next start finishes the swap.
            }
        }
        catch (BackupException)
        {
            await TryRollbackAsync(session.StagingDir, oldDir);
            throw;
        }
        catch (Exception ex)
        {
            await TryRollbackAsync(session.StagingDir, oldDir);
            throw new BackupException(BackupMessages.NothingRestored, ex);
        }

        // The balances matched: lock the books. The owner unlocks with the backup's passphrase.
        hostControl.LockBooks();
        sessions.Remove(id);
        MakeBackup.TryDelete(session.StagingDir);

        var balances = restored.AccountBalances ?? Array.Empty<AccountBalanceInfo>();
        var debitBalances = balances.Where(a => a.Balance > 0m).Sum(a => a.Balance);
        var creditBalances = -balances.Where(a => a.Balance < 0m).Sum(a => a.Balance);

        return new ConfirmRestoreResult(
            restored.TotalDebits, restored.TotalCredits, restored.Periods,
            safetyFileName, session.BroughtUpToDate, session.BackupAppVersion, session.BackupMadeAtUtc,
            RestoredDebitBalances: debitBalances,
            RestoredCreditBalances: creditBalances,
            RestoredNetIncome: restored.NetIncome,
            ReopenedLockedPeriods: session.LockedPeriodsToReopen.Count > 0,
            ReopenedPeriodNames: session.LockedPeriodsToReopen,
            NoBooksYet: noBooksYet);
    }

    /// <summary>
    /// Puts the backup's fingerprint key back through the current host's own key store,
    /// so on desktop it is DPAPI-locked to the current Windows user again. A pre-fix backup
    /// carrying the raw entry was already swapped into place by the swap itself.
    /// </summary>
    private void RestoreFingerprintKey(RestoreSession session)
    {
        var sealedPath = Path.Combine(session.StagingDir, "pii-fingerprint.key.sealed");
        if (!File.Exists(sealedPath))
        {
            return;
        }

        var sealedBlob = File.ReadAllBytes(sealedPath);
        byte[] raw;
        try
        {
            raw = keys.OpenWithDataKey(session.BackupDataKey, BackupKeyPurposes.FingerprintKey, sealedBlob);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(sealedBlob);
        }

        try
        {
            fingerprintKeys.WriteRaw(raw);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(raw);
        }

        File.Delete(sealedPath);
    }

    internal static bool SummariesMatch(BackupBooksSummary restored, BackupBooksSummary backup)
    {
        if (restored.Entries != backup.Entries
            || restored.Documents != backup.Documents
            || restored.NetIncome != backup.NetIncome)
        {
            return false;
        }

        var backupMap = (backup.AccountBalances ?? Array.Empty<AccountBalanceInfo>())
            .ToDictionary(a => a.Code, a => a.Balance, StringComparer.Ordinal);
        foreach (var account in restored.AccountBalances ?? Array.Empty<AccountBalanceInfo>())
        {
            if (!backupMap.TryGetValue(account.Code, out var expected) || expected != account.Balance)
            {
                return false;
            }

            backupMap.Remove(account.Code);
        }

        // Accounts that only existed before the backup must not be left over either.
        return backupMap.Values.All(b => b == 0m);
    }

    private async Task TryRollbackAsync(string stagingDir, string oldDir)
    {
        bool complete;
        try
        {
            complete = await swap.RollbackAsync(stagingDir, oldDir, CancellationToken.None);
        }
        catch (Exception)
        {
            // A failed rollback must never mask the original restore failure; the journal stays.
            complete = false;
        }

        if (complete)
        {
            // The key file on disk is the one the books use again; reload so the masker matches.
            masker.Reload();
            hostControl.RestoreFinished();
            MakeBackup.TryDelete(stagingDir);
        }
        else
        {
            // The roll back could not finish: leave the journal for the next start and keep the
            // gate closed, instead of opening it as if all were well. Reload the key file too, so
            // the running masker does not keep the backup's key over the half-rolled-back books.
            masker.Reload();
            throw new BackupException(BackupMessages.RollbackIncomplete);
        }
    }
}
