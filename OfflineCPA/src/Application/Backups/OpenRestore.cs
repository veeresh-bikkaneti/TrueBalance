using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Backups;

/// <summary>
/// Restore step 1: opens a backup from the listed folders with the passphrase or
/// the recovery code from the backup day, verifies the whole file, stages it
/// inside the data folder, brings an older schema up to date on the staged copy
/// only, and returns both summaries plus the compare. Nothing in the books changes.
/// </summary>
public sealed class OpenRestore(
    IBackupPaths paths,
    IBackupKeys keys,
    IBackupBundleReader bundleReader,
    IBooksSummaryStore summaries,
    IBookSettingsStore settings,
    ILedgerStore ledger,
    RestoreSessionStore sessions,
    IClock clock)
{
    public const string LocalUserId = "local";

    public async Task<OpenRestoreResult> HandleAsync(string fileName, string secret, bool recovery, CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var path = FolderRules.ResolveListedFile(paths, book?.BackupFolder, fileName);
        var now = clock.UtcNow;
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
            catch (Application.Uploads.VaultException)
            {
                await AuditFailedAsync(now, ct);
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
            catch (BackupFormatException)
            {
                await AuditFailedAsync(now, ct);
                MakeBackup.TryDelete(staging);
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

        try
        {
            var booksKey = keys.OpenBooksKeySeal(dataKey, await File.ReadAllBytesAsync(Path.Combine(staging, "truebalance.bookskey.vault"), ct));

            var known = summaries.KnownSchemaIds();
            var latest = summaries.LatestSchemaId();
            var broughtUpToDate = false;
            if (!known.Contains(header.SchemaId))
            {
                MakeBackup.TryDelete(staging);
                throw new BackupException(BackupMessages.NewerVersion);
            }

            if (header.SchemaId != latest)
            {
                await summaries.MigrateStagedAsync(staging, booksKey, latest, ct);
                broughtUpToDate = true;
            }

            var backupSummary = await summaries.ReadStagedSummaryAsync(staging, booksKey, ct);
            var liveSummary = await summaries.ReadLiveSummaryAsync(ct);
            var compare = Compare(liveSummary, backupSummary);

            var session = sessions.Create(new RestoreSession(
                Guid.NewGuid(), now.AddMinutes(15), staging, dataKey, booksKey,
                backupSummary, compare, header.AppVersion, broughtUpToDate, header.MadeAtUtc, header.SchemaId));

            return new OpenRestoreResult(
                session.Id.ToString("N"), backupSummary, liveSummary, compare, header.AppVersion, broughtUpToDate, header.MadeAtUtc);
        }
        catch (BackupException)
        {
            MakeBackup.TryDelete(staging);
            throw;
        }
        catch (Exception)
        {
            MakeBackup.TryDelete(staging);
            throw;
        }
    }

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
        var backupDocs = new HashSet<string>(backup.DocumentNames, StringComparer.OrdinalIgnoreCase);
        var removedEntries = live.EntryIds.Count(id => !backupIds.Contains(id));
        var removedDocuments = live.DocumentNames.Count(n => !backupDocs.Contains(n));
        var returnedEntries = backup.EntryIds.Count(id => !live.EntryIds.Contains(id));
        var returnedDocuments = backup.DocumentNames.Count(n => !backupDocs.Contains(n) && !live.DocumentNames.Contains(n, StringComparer.OrdinalIgnoreCase));

        var byKey = backup.Periods.ToDictionary(p => (p.Name, p.StartDate, p.EndDate));
        var periods = live.Periods.Select(p =>
        {
            byKey.TryGetValue((p.Name, p.StartDate, p.EndDate), out var b);
            return new PeriodCompare(p.Name, p.StartDate, p.EndDate, p.IsLocked, p.LockedAtUtc,
                b?.IsLocked ?? false, b is not null && b.Total == p.Total);
        }).ToList();
        foreach (var p in backup.Periods.Where(p => !live.Periods.Any(l => (l.Name, l.StartDate, l.EndDate) == (p.Name, p.StartDate, p.EndDate))))
        {
            periods.Add(new PeriodCompare(p.Name, p.StartDate, p.EndDate, false, null, p.IsLocked, TotalsSame: false));
        }

        return new RestoreCompare(removedEntries, removedDocuments, returnedEntries, returnedDocuments, periods);
    }
}
