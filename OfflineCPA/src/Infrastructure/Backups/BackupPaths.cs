using System.Reflection;
using Application.Backups;
using Infrastructure.Data;
using Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Infrastructure.Backups;

/// <summary>
/// Every backup path, found through the host's own abstractions: the registered
/// database location gives the data folder, the upload options the vault folder,
/// the PII options the fingerprint key. No hard-coded OS paths.
/// </summary>
public sealed class BackupPaths : IBackupPaths
{
    public BackupPaths(BooksDatabaseLocation location, IOptions<UploadOptions> uploads, IOptions<PiiOptions> pii)
    {
        DatabaseFile = location.DatabasePath;
        DataFolder = Path.GetDirectoryName(DatabaseFile)!;
        BooksKeyVaultFile = Path.Combine(DataFolder, Path.GetFileNameWithoutExtension(DatabaseFile) + ".bookskey.vault");
        UploadsFolder = Path.GetFullPath(uploads.Value.Directory);
        VaultSettingsFile = Path.Combine(UploadsFolder, "vault.json");
        var fingerprint = pii.Value.FingerprintKeyPath;
        FingerprintKeyFile = Path.IsPathRooted(fingerprint) ? fingerprint : Path.GetFullPath(fingerprint);
        SafetyCopiesFolder = Path.Combine(DataFolder, "safety-copies");
        StagingRoot = Path.Combine(DataFolder, ".restore");
        BackupIndexFile = Path.Combine(DataFolder, "backups-index.json");
        AppVersion = typeof(BackupPaths).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "0.0.0";
    }

    public string DataFolder { get; }
    public string DatabaseFile { get; }
    public string BooksKeyVaultFile { get; }
    public string FingerprintKeyFile { get; }
    public string UploadsFolder { get; }
    public string VaultSettingsFile { get; }
    public string SafetyCopiesFolder { get; }
    public string StagingRoot { get; }
    public string BackupIndexFile { get; }
    public string AppVersion { get; }

    public bool IsInsideDataFolder(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetFullPath(DataFolder);
        return full.Equals(root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsNetworkPath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        if (path.StartsWith("\\\\", StringComparison.Ordinal))
        {
            return true;
        }

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return false;
        }

        // A local device path (\\?\C:\...) is local; only \\?\UNC\... names a network share.
        if (full.StartsWith("\\\\?\\", StringComparison.Ordinal))
        {
            return full.StartsWith("\\\\?\\UNC\\", StringComparison.OrdinalIgnoreCase);
        }

        // Resolve links and junctions first, so a local folder that points to a network share is refused.
        var resolved = ResolveLink(full);
        if (resolved.StartsWith("\\\\", StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            var root = Path.GetPathRoot(resolved);
            return root is not null && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception)
        {
            // A root that cannot be probed is treated as local; the writable check still applies.
            return false;
        }
    }

    private static string ResolveLink(string full)
    {
        try
        {
            if (File.Exists(full))
            {
                return File.ResolveLinkTarget(full, returnFinalTarget: true)?.FullName ?? full;
            }

            if (Directory.Exists(full))
            {
                return Directory.ResolveLinkTarget(full, returnFinalTarget: true)?.FullName ?? full;
            }
        }
        catch (Exception)
        {
            // Unresolvable stays as-is; the UNC prefix check above already caught plain UNC paths.
        }

        return full;
    }

    public bool FolderExistsAndWritable(string path)
    {
        if (!Directory.Exists(path))
        {
            return false;
        }

        try
        {
            var probe = Path.Combine(path, ".tb-write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(probe, Array.Empty<byte>());
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public long FreeSpaceBytes(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return root is null ? 0 : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    public string? VolumeRoot(string path)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(path));
        }
        catch (Exception)
        {
            return null;
        }
    }

    public int CountSealedDocuments(string uploadsFolder) => ListSealedDocumentNames(uploadsFolder).Count;

    public IReadOnlyList<string> ListSealedDocumentNames(string uploadsFolder)
    {
        if (!Directory.Exists(uploadsFolder))
        {
            return Array.Empty<string>();
        }

        return Directory.GetFiles(uploadsFolder)
            .Select(Path.GetFileName)
            .Where(n => n is not null && BackupEntries.IsSealedDocumentFileName(n))
            .Cast<string>()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
    }
}
