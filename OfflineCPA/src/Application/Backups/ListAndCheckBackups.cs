using Application.Interfaces;

namespace Application.Backups;

/// <summary>Lists the .tbbackup files in the backup folder and the safety-copy folder, with their check status.</summary>
public sealed class ListBackups(
    IBackupPaths paths,
    IBackupBundleReader bundleReader,
    IBackupIndexStore index,
    IBookSettingsStore settings)
{
    public async Task<IReadOnlyList<BackupFileInfo>> HandleAsync(CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var indexData = await index.LoadAsync(ct);
        var result = new List<BackupFileInfo>();

        var folders = new List<(string Folder, bool IsSafety)>();
        if (!string.IsNullOrWhiteSpace(book?.BackupFolder))
        {
            folders.Add((Path.GetFullPath(book.BackupFolder), false));
        }

        folders.Add((paths.SafetyCopiesFolder, true));

        foreach (var (folder, isSafety) in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var file in Directory.GetFiles(folder, "*.tbbackup").OrderByDescending(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                DateTime madeAt;
                try
                {
                    madeAt = (await bundleReader.ReadHeaderAsync(file, ct)).MadeAtUtc;
                }
                catch (BackupFormatException)
                {
                    madeAt = DateTime.MinValue;
                }

                var size = new FileInfo(file).Length;
                var headerReadable = madeAt != DateTime.MinValue;
                indexData.TryGetValue(file, out var entry);
                var status = !headerReadable || entry is { Damaged: true } ? "Damaged" : entry is null ? "Not checked" : "Checked";
                result.Add(new BackupFileInfo(
                    name, madeAt, size, entry?.EntriesUpTo, status, entry?.CheckedAtUtc, isSafety,
                    Usable: headerReadable && entry is not { Damaged: true }));
            }
        }

        return result.OrderByDescending(r => r.MadeAtUtc).ToList();
    }
}

/// <summary>Checks one listed backup again, reading from the device with a fresh handle. A failed recheck marks it Damaged.</summary>
public sealed class CheckBackup(
    IBackupPaths paths,
    IBackupKeys keys,
    IBackupBundleReader bundleReader,
    IBackupIndexStore index,
    IBookSettingsStore settings,
    IClock clock)
{
    public async Task<BackupFileInfo> HandleAsync(string fileName, CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var path = FolderRules.ResolveListedFile(paths, book?.BackupFolder, fileName);
        var dataKey = keys.GetDataKey();
        try
        {
            var verified = await bundleReader.VerifyAsync(path, dataKey, ct);
            await index.RecordCheckedAsync(path, verified.Entries.Count, 0, clock.UtcNow, ct);
            return new BackupFileInfo(
                Path.GetFileName(path), verified.Header.MadeAtUtc, new FileInfo(path).Length,
                verified.Entries.Count, "Checked", clock.UtcNow,
                path.StartsWith(paths.SafetyCopiesFolder, StringComparison.OrdinalIgnoreCase), Usable: true);
        }
        catch (BackupFormatException)
        {
            await index.RecordDamagedAsync(path, ct);
            throw new BackupException(BackupMessages.Damaged);
        }
    }
}
