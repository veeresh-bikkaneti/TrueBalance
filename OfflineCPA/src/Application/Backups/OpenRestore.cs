using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Backups;

/// <summary>
/// Restore step 1: opens a backup from the listed folders or from any file path,
/// with the passphrase or the recovery code from the backup day, verifies the
/// whole file, stages it inside the data folder, brings an older schema up to
/// date on the staged copy only, and returns both summaries plus the compare.
/// Nothing in the books changes. When no vault exists yet (a new computer),
/// the live side is empty and the confirm step needs no typed RESTORE.
/// </summary>
public sealed class OpenRestore(
    IBackupPaths paths,
    IBackupKeys keys,
    IBackupBundleReader bundleReader,
    IBooksSummaryStore summaries,
    IBookSettingsStore settings,
    ILedgerStore ledger,
    IVaultControl vault,
    RestoreSessionStore sessions,
    IClock clock)
{
    public const string LocalUserId = "local";

    /// <summary>Opens a backup listed in the backup folder or the safety-copy folder, by plain file name.</summary>
    public async Task<OpenRestoreResult> HandleAsync(string fileName, string secret, bool recovery, CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var path = FolderRules.ResolveListedFile(paths, book?.BackupFolder, fileName);
        return await OpenCoreAsync(path, secret, recovery, ct);
    }

    /// <summary>Opens a backup by full path (a read-only USB stick works). The file's folder gets the network rule.</summary>
    public async Task<OpenRestoreResult> HandleFileAsync(string filePath, string secret, bool recovery, CancellationToken ct = default)
    {
        var path = FolderRules.ResolveBackupFilePath(paths, filePath);
        return await OpenCoreAsync(path, secret, recovery, ct);
    }

    private async Task<OpenRestoreResult> OpenCoreAsync(string path, string secret, bool recovery, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var noBooksYet = !vault.Created;
        var staging = Path.Combine(paths.StagingRoot, "restore-" + Guid.NewGuid().ToString("N"));

        BackupHeader header;
        byte[] dataKey;
        try
        {
            header = await bundleReader.ReadHeaderAsync(path, ct);
            if (header.Version > 1)
            {
                throw new BackupFormatException(BackupFormatErrorKind.NewerVersion, BackupMessages.NewerVersion);
            }

            try
            {
                dataKey = keys.OpenKeySlots(header.VaultSlots, secret, recovery);
            }
            catch (Application.Uploads.VaultException ex)
            {
                await AuditFailedAsync(now, ct);
                if (ex.Message.Contains("damaged", StringComparison.OrdinalIgnoreCase))
                {
                    throw new BackupException(BackupMessages.Damaged);
                }

                throw new BackupException(BackupMessages.WrongSecret(header.MadeAtUtc));
            }

            VerifiedBackup verified;
            try
            {
                verified = await bundleReader.VerifyAsync(path, dataKey, ct);
            }
            catch (BackupFormatException e) when (e.Kind == BackupFormatErrorKind.Damaged)
            {
                await AuditFailedAsync(now, ct);
                throw new BackupException(BackupMessages.Damaged);
            }

            if (paths.FreeSpaceBytes(paths.DataFolder) < verified.TotalPlainBytes)
            {
                await AuditFailedAsync(now, ct);
                throw new BackupException(BackupMessages.NotEnoughSpace(verified.TotalPlainBytes));
            }

            Directory.CreateDirectory(staging);
            try
            {
                await bundleReader.ExtractToAsync(path, dataKey, staging, ct);
            }
            catch (OperationCanceledException)
            {
                // A cancel is not damage: no audit row, just cleanup by the outer handler.
                MakeBackup.TryDelete(staging);
                throw;
            }
            catch (Exception)
            {
                await AuditFailedAsync(now, ct);
                throw new BackupException(BackupMessages.Damaged);
            }
        }
        catch (BackupFormatException e) when (e.Kind == BackupFormatErrorKind.NewerVersion)
        {
            throw new BackupException(BackupMessages.NewerVersion);
        }
        catch (BackupFormatException)
        {
            await AuditFailedAsync(now, ct);
            throw new BackupException(BackupMessages.Damaged);
        }
        catch (BackupException)
        {
            MakeBackup.TryDelete(staging);
            throw;
        }

        try
        {
            var booksKey = keys.OpenBooksKeySeal(dataKey, await File.ReadAllBytesAsync(Path.Combine(staging, "truebalance.bookskey.vault"), ct));

            var known = summaries.KnownSchemaIds();
            var latest = summaries.LatestSchemaId();
            var broughtUpToDate = false;
            if (!known.Contains(header.SchemaId))
            {
                throw new BackupException(BackupMessages.NewerVersion);
            }

            // Every backup, current schema too: an older app may have left accounts or kinds out.
            await summaries.BringStagedUpToDateAsync(staging, booksKey, ct);
            broughtUpToDate = header.SchemaId != latest;

            var backupSummary = await summaries.ReadStagedSummaryAsync(staging, booksKey, ct);
            var liveSummary = noBooksYet ? EmptySummary() : await summaries.ReadLiveSummaryAsync(ct);

            var compare = Compare(liveSummary, backupSummary);

            var session = sessions.Create(new RestoreSession(
                Guid.NewGuid(), now.AddMinutes(15), staging, dataKey, booksKey,
                backupSummary, compare, header.AppVersion, broughtUpToDate, header.MadeAtUtc, header.SchemaId,
                compare.LockedPeriodsToReopen ?? Array.Empty<string>(), noBooksYet));

            return new OpenRestoreResult(
                session.Id.ToString("N"), backupSummary, liveSummary, compare, header.AppVersion, broughtUpToDate, header.MadeAtUtc, noBooksYet);
        }
        catch (Exception)
        {
            MakeBackup.TryDelete(staging);
            throw;
        }
    }

    private static BackupBooksSummary EmptySummary() => new(
        0, null, 0, Array.Empty<PeriodLockInfo>(), 0m, 0m, 0m,
        Array.Empty<Guid>(), Array.Empty<string>());

    private async Task AuditFailedAsync(DateTime now, CancellationToken ct)
    {
        try
        {
            await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                LedgerAction.BackupOpenFailed, LedgerAction.BackupOpenFailed.ToEventName(), LocalUserId, now), ct);
            await ledger.SaveChangesAsync(ct);
        }
        catch (Exception)
        {
            // The audit write must never mask the original open failure.
        }
    }

    internal static RestoreCompare Compare(BackupBooksSummary live, BackupBooksSummary backup)
    {
        var backupIds = new HashSet<Guid>(backup.EntryIds);
        var liveNames = new HashSet<string>(live.DocumentNames, StringComparer.OrdinalIgnoreCase);
        var backupDocs = new HashSet<string>(backup.DocumentNames, StringComparer.OrdinalIgnoreCase);

        var removedEntries = live.EntryIds.Count(id => !backupIds.Contains(id));
        var removedDocuments = live.DocumentNames.Count(n => !backupDocs.Contains(n));
        var returnedEntries = backup.EntryIds.Count(id => !live.EntryIds.Contains(id));
        var returnedDocuments = backup.DocumentNames.Count(n => !liveNames.Contains(n));

        var byKey = backup.Periods.ToDictionary(p => (p.Name, p.StartDate, p.EndDate));
        var periods = live.Periods.Select(p =>
        {
            byKey.TryGetValue((p.Name, p.StartDate, p.EndDate), out var b);
            // Compare periods by per-account totals when both sides carry them; the debit sum alone
            // cannot see a reclass between two accounts in the same period.
            var totalsSame = b is not null && b.Total == p.Total;
            if (totalsSame && live.PeriodAccounts is not null && backup.PeriodAccounts is not null)
            {
                var liveMap = live.PeriodAccounts.Where(x => x.PeriodId == p.PeriodId).ToDictionary(x => x.AccountId, x => x.DebitTotal);
                var backupMap = backup.PeriodAccounts.Where(x => x.PeriodId == p.PeriodId).ToDictionary(x => x.AccountId, x => x.DebitTotal);
                totalsSame = liveMap.Count == backupMap.Count
                    && liveMap.All(kv => backupMap.TryGetValue(kv.Key, out var v) && v == kv.Value);
            }

            return new PeriodCompare(p.Name, p.StartDate, p.EndDate, p.IsLocked, p.LockedAtUtc,
                b?.IsLocked ?? false, totalsSame);
        }).ToList();
        foreach (var p in backup.Periods.Where(p => !live.Periods.Any(l => (l.Name, l.StartDate, l.EndDate) == (p.Name, p.StartDate, p.EndDate))))
        {
            periods.Add(new PeriodCompare(p.Name, p.StartDate, p.EndDate, false, null, p.IsLocked, TotalsSame: false));
        }

        var lockedNow = live.Periods.Where(p => p.IsLocked).ToList();
        // Both locked-now-not-in-backup and removed-entries-inside-a-locked-period need the
        // typed UNLOCK confirm, so both feed the period-name list.
        var removedDates = (live.EntryDates ?? Array.Empty<EntryDateInfo>())
            .Where(ed => !backupIds.Contains(ed.EntryId))
            .Select(ed => ed.Date)
            .ToList();
        var reopenNames = lockedNow
            .Where(p => !(byKey.TryGetValue((p.Name, p.StartDate, p.EndDate), out var b) && b.IsLocked)
                || removedDates.Any(d => d >= p.StartDate && d <= p.EndDate))
            .Select(p => p.Name)
            .ToList();
        var touchesLocked = reopenNames.Count > 0;

        return new RestoreCompare(
            removedEntries, removedDocuments, returnedEntries, returnedDocuments, periods,
            RemovedTrips: Math.Max(0, live.Trips - backup.Trips),
            RemovedExpenses: Math.Max(0, live.Expenses - backup.Expenses),
            RemovedVendors: Math.Max(0, live.Vendors - backup.Vendors),
            RemovedPaymentLinks: Math.Max(0, live.PaymentLinks - backup.PaymentLinks),
            RemovedPaperRecords: Math.Max(0, live.PaperRecords - backup.PaperRecords),
            RemovedAccounts: Math.Max(0, live.Accounts - backup.Accounts),
            TouchesLockedPeriods: touchesLocked,
            LockedPeriodsToReopen: reopenNames);
    }
}
