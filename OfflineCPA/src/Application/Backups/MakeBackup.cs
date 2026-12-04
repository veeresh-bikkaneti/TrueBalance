using Application.Interfaces;
using Application.Uploads;
using Domain.Entities;
using Domain.Enums;

namespace Application.Backups;

/// <summary>
/// Makes one backup: a consistent encrypted snapshot of the books plus the key
/// files and every sealed document, sealed into one file in the chosen folder,
/// verified right after it is written. Books must be unlocked.
/// </summary>
public sealed class MakeBackup(
    IBackupPaths paths,
    IBackupKeys keys,
    IFingerprintKeyStore fingerprintKeys,
    IBooksKeyStore booksKeys,
    IBackupSnapshot snapshot,
    IBackupBundleWriter bundleWriter,
    IBackupIndexStore index,
    IBookSettingsStore settings,
    ILedgerStore ledger,
    IBooksSummaryStore summaries,
    IClock clock)
{
    public const string LocalUserId = "local";

    /// <param name="targetFolder">Override folder (the safety copy goes under the data folder); null means the saved setting.</param>
    public async Task<MakeBackupResult> HandleAsync(string? targetFolder, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var dataKey = keys.GetDataKey(); // the vault-locked error while locked
        if (booksKeys.GetKey() is null)
        {
            throw new VaultLockedException();
        }

        var book = await settings.GetAsync(ct) ?? throw new BackupException("Set up your books first.");
        var folder = string.IsNullOrWhiteSpace(targetFolder) ? book.BackupFolder : targetFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new BackupException(BackupMessages.PickFolderFirst);
        }

        // An explicit target folder is the internal safety copy under the data folder; the user-chosen folder never may be.
        var folderFull = Path.GetFullPath(folder);
        if (targetFolder is not null)
        {
            Directory.CreateDirectory(folderFull); // the safety-copy folder is ours to create
        }

        FolderRules.ValidateForWrite(paths, folderFull, allowInsideDataFolder: targetFolder is not null);

        // The books key seal must exist so the backup can carry it.
        booksKeys.RewrapWithVault();

        var staging = Path.Combine(paths.StagingRoot, "make-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var snapshotPath = await snapshot.SnapshotDatabaseAsync(staging, ct);
            var entries = BuildEntries(snapshotPath, staging, dataKey);
            var fileName = UniqueFileName(folderFull, now);
            var vaultSlots = await File.ReadAllBytesAsync(paths.VaultSettingsFile, ct);
            var verified = await bundleWriter.WriteAndVerifyAsync(
                folderFull, fileName, entries, summaries.LatestSchemaId(), now, paths.AppVersion, vaultSlots, dataKey, ct);

            var live = await summaries.ReadLiveSummaryAsync(ct);
            var finalPath = Path.Combine(folderFull, fileName);
            await index.RecordCheckedAsync(finalPath, live.Entries, live.Documents, now, ct);

            // The file is written and verified; a concurrent posting transaction locking the
            // books must not fail the backup over its own bookkeeping metadata. The internal
            // safety copy (explicit target folder) writes no metadata at all, so a rolled-back
            // restore leaves the books byte-identical.
            if (string.IsNullOrWhiteSpace(targetFolder))
            {
                try
                {
                    book.LastBackupAtUtc = now;
                    await settings.SaveAsync(book, ct);

                    await ledger.AppendAuditAsync(LedgerAuditRecord.For(
                        LedgerAction.BackupMade, LedgerAction.BackupMade.ToEventName(), LocalUserId, now,
                        details: $"entries={live.Entries};documents={live.Documents}"), ct);
                    await ledger.SaveChangesAsync(ct);
                }
                catch (Exception)
                {
                    // The verified backup file stands; the reminder time and audit line land on the next backup.
                }
            }

            return new MakeBackupResult(fileName, new FileInfo(finalPath).Length, live.Entries, live.Documents, now);
        }
        finally
        {
            TryDelete(staging);
        }
    }

    private IReadOnlyList<BackupEntrySource> BuildEntries(string snapshotPath, string staging, byte[] dataKey)
    {
        // The fingerprint key travels sealed with the backup's own data key, never as the
        // DPAPI-locked file, so a restore works on another computer or Windows account.
        var rawFingerprintKey = fingerprintKeys.ReadRaw();
        byte[] sealedFingerprintKey;
        try
        {
            sealedFingerprintKey = keys.SealWithDataKey(dataKey, BackupKeyPurposes.FingerprintKey, rawFingerprintKey);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(rawFingerprintKey);
        }

        var sealedKeyPath = Path.Combine(staging, "pii-fingerprint.key.sealed");
        File.WriteAllBytes(sealedKeyPath, sealedFingerprintKey);

        var entries = new List<BackupEntrySource>
        {
            new("truebalance.db", snapshotPath),
            new("truebalance.bookskey.vault", paths.BooksKeyVaultFile),
            new("pii-fingerprint.key.sealed", sealedKeyPath),
            new("user-assets/vault.json", paths.VaultSettingsFile),
        };
        foreach (var name in paths.ListSealedDocumentNames(paths.UploadsFolder))
        {
            entries.Add(new BackupEntrySource("user-assets/" + name, Path.Combine(paths.UploadsFolder, name)));
        }

        foreach (var entry in entries)
        {
            if (!File.Exists(entry.AbsolutePath))
            {
                throw new BackupException(BackupMessages.FolderMissing);
            }
        }

        return entries;
    }

    private static string UniqueFileName(string folder, DateTime nowUtc)
    {
        var local = nowUtc.ToLocalTime();
        var name = $"TrueBalance-{local:yyyy-MM-dd-HHmm}.tbbackup";
        if (File.Exists(Path.Combine(folder, name)))
        {
            name = $"TrueBalance-{local:yyyy-MM-dd-HHmmss}.tbbackup";
        }

        return name;
    }

    /// <summary>Best-effort recursive delete of a staging folder; used by the swap and the startup sweep too.</summary>
    public static void TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch (IOException)
        {
            // Staging cleanup is best effort; the next run uses a fresh folder.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
