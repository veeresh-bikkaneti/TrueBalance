using System.Security.Cryptography;

namespace Infrastructure.Pii;

/// <summary>
/// The Windows-desktop fingerprint key store: the key file holds the key
/// wrapped with Windows DPAPI for the current user
/// (ProtectedData.Protect/Unprotect with DataProtectionScope.CurrentUser,
/// which only the same Windows user can undo
/// [High 2/2: learn.microsoft.com/dotnet/api/system.security.cryptography.protecteddata.protect]),
/// so a copied data folder cannot be used to work tokens back into numbers.
/// Same fail-closed rules as <see cref="LocalFingerprintKeyStore"/>: a file
/// that is unreadable or too short stops startup and is never overwritten.
/// </summary>
public static class DpapiFingerprintKeyStore
{
    private const int KeyBytes = 32;
    private const int MinKeyBytes = 16;
    private const int MinWrappedBytes = 64;

    /// <summary>Fixed, non-secret entropy binding the blob to this app's key files [Inferred].</summary>
    private static readonly byte[] Entropy = "TrueBalance-fingerprint"u8.ToArray();

    public static byte[] LoadOrCreate(string path) => LoadOrCreate(path, out _);

    /// <summary>Reads the raw key from an existing file. Fails closed when the file is missing or unreadable.</summary>
    public static byte[] ReadRaw(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException("The PII fingerprint key file is missing.");
        }

        return Unprotect(fullPath, File.ReadAllBytes(fullPath));
    }

    /// <summary>Writes the raw key wrapped for the current Windows user only, overwriting any existing file.</summary>
    public static void Write(string path, byte[] key)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var blob = Protect(key);
        using var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write);
        stream.Write(blob);
    }

    public static byte[] LoadOrCreate(string path, out bool generated)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "The DPAPI fingerprint key store exists only on Windows; Server mode keeps the plain key file.");
        }

        generated = false;
        var fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath))
        {
            return Unprotect(fullPath, File.ReadAllBytes(fullPath));
        }

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var key = RandomNumberGenerator.GetBytes(KeyBytes);
        var blob = Protect(key);
        try
        {
            using var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write);
            stream.Write(blob);
        }
        catch (IOException) when (File.Exists(fullPath))
        {
            // Another process or thread created the key first; use theirs.
            return Unprotect(fullPath, File.ReadAllBytes(fullPath));
        }

        generated = true;
        return key;
    }

    private static byte[] Protect(byte[] key)
    {
        return OperatingSystem.IsWindows()
            ? ProtectedData.Protect(key, Entropy, DataProtectionScope.CurrentUser)
            : throw new PlatformNotSupportedException();
    }

    private static byte[] Unprotect(string fullPath, byte[] blob)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                if (blob.Length >= MinWrappedBytes)
                {
                    var key = ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);
                    if (key.Length >= MinKeyBytes)
                    {
                        return key;
                    }
                }
            }
            catch (CryptographicException)
            {
                // Fall through to the fail-closed message below.
            }
        }

        throw new InvalidOperationException(
            $"The PII fingerprint key file '{fullPath}' is unreadable. Restore the key file from a backup " +
            "on the same Windows account, or delete the file on purpose to start a new one " +
            "(earlier fingerprints will no longer match).");
    }
}
