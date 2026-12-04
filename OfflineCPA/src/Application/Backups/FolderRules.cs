namespace Application.Backups;

/// <summary>The backup-folder rules: local folders only, never inside the data folder, always reachable and writable.</summary>
public static class FolderRules
{
    /// <summary>Validates a folder for writing backups. Throws <see cref="BackupException"/> with the screen message.</summary>
    /// <param name="allowInsideDataFolder">True only for the internal safety-copy folder, which lives under the data folder on purpose.</param>
    public static void ValidateForWrite(IBackupPaths paths, string folder, bool allowInsideDataFolder = false)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new BackupException(BackupMessages.PickFolderFirst);
        }

        // The UNC check runs on the raw input too: GetFullPath would mangle a \\server\share prefix on a non-Windows host.
        if (paths.IsNetworkPath(folder))
        {
            throw new BackupException(BackupMessages.NetworkFolder);
        }

        var full = Path.GetFullPath(folder);
        if (paths.IsNetworkPath(full))
        {
            throw new BackupException(BackupMessages.NetworkFolder);
        }

        if (!allowInsideDataFolder && paths.IsInsideDataFolder(full))
        {
            throw new BackupException(BackupMessages.InsideDataFolder);
        }

        if (!Directory.Exists(full))
        {
            throw new BackupException(BackupMessages.FolderNotThere);
        }

        if (!paths.FolderExistsAndWritable(full))
        {
            throw new BackupException(BackupMessages.FolderNotWritable);
        }
    }

    /// <summary>Resolves a full path to an existing .tbbackup file, readable even from a read-only drive. The file's folder gets the network rule.</summary>
    public static string ResolveBackupFilePath(IBackupPaths paths, string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new BackupException(BackupMessages.Damaged);
        }

        // The UNC check runs on the raw input too: GetFullPath would mangle a \\server\share prefix on a non-Windows host.
        if (filePath.StartsWith("\\\\", StringComparison.Ordinal))
        {
            throw new BackupException(BackupMessages.NetworkFolder);
        }

        string full;
        try
        {
            full = Path.GetFullPath(filePath);
        }
        catch (Exception)
        {
            throw new BackupException(BackupMessages.Damaged);
        }

        var name = Path.GetFileName(full);
        if (!name.EndsWith(".tbbackup", StringComparison.OrdinalIgnoreCase)
            || name.Contains("..", StringComparison.Ordinal))
        {
            throw new BackupException(BackupMessages.Damaged);
        }

        // Network folders are refused first, even for a path that also does not exist.
        var folder = Path.GetDirectoryName(full)!;
        if (paths.IsNetworkPath(full) || paths.IsNetworkPath(folder))
        {
            throw new BackupException(BackupMessages.NetworkFolder);
        }

        if (!File.Exists(full))
        {
            throw new BackupException(BackupMessages.BackupFileMissing);
        }

        // Read-only is fine: the file is only ever opened for reading.
        return full;
    }

    /// <summary>Resolves a plain file name (never a path) inside the backup folder or the safety-copy folder.</summary>
    public static string ResolveListedFile(IBackupPaths paths, string? backupFolder, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName.IndexOfAny(new[] { '/', '\\', ':' }) >= 0
            || fileName.Contains("..", StringComparison.Ordinal)
            || !fileName.EndsWith(".tbbackup", StringComparison.OrdinalIgnoreCase))
        {
            throw new BackupException(BackupMessages.Damaged);
        }

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(backupFolder) && Directory.Exists(backupFolder))
        {
            candidates.Add(Path.Combine(Path.GetFullPath(backupFolder), fileName));
        }

        candidates.Add(Path.Combine(paths.SafetyCopiesFolder, fileName));

        var found = candidates.FirstOrDefault(File.Exists)
            ?? throw new BackupException(BackupMessages.FolderMissing);
        return found;
    }
}
