using System.Text.RegularExpressions;

namespace Infrastructure.Backups;

/// <summary>
/// The fixed list of entry names a backup may hold: the database, the books key
/// seal, the fingerprint key, the vault settings, and sealed documents. No "..",
/// no absolute paths, no links (extraction only ever creates plain files).
/// </summary>
public static class BackupEntries
{
    public const string Database = "truebalance.db";
    public const string BooksKeySeal = "truebalance.bookskey.vault";
    public const string FingerprintKey = "pii-fingerprint.key";

    /// <summary>The fingerprint key sealed with the backup's own data key, so it travels to another computer.</summary>
    public const string FingerprintKeySealed = "pii-fingerprint.key.sealed";
    public const string VaultSettings = "user-assets/vault.json";
    public const string UploadsPrefix = "user-assets/";

    // FingerprintKey stays allowed so pre-fix backups (which carry the raw entry) still restore
    // on the same computer; new backups write FingerprintKeySealed instead.
    private static readonly HashSet<string> Exact = new(StringComparer.Ordinal)
    {
        Database, BooksKeySeal, FingerprintKey, FingerprintKeySealed, VaultSettings
    };


    private static readonly Regex SealedDocument = new("^[0-9a-f]{32}\\.[a-z0-9]{1,10}\\.enc$", RegexOptions.Compiled);

    public static bool IsAllowed(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 300)
        {
            return false;
        }

        if (name.Contains("..", StringComparison.Ordinal)
            || name.Contains('\\')
            || name.IndexOf(':') >= 0
            || Path.IsPathRooted(name))
        {
            return false;
        }

        if (Exact.Contains(name))
        {
            return true;
        }

        return name.StartsWith(UploadsPrefix, StringComparison.Ordinal)
            && SealedDocument.IsMatch(name[UploadsPrefix.Length..]);
    }

    /// <summary>True for a sealed document file name in an uploads folder: a GUID in N format, the extension, then .enc.</summary>
    public static bool IsSealedDocumentFileName(string fileName) => SealedDocument.IsMatch(fileName);
}
