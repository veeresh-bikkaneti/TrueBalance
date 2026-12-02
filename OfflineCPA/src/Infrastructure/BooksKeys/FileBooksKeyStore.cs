using System.IO;
using Infrastructure.Vault;

namespace Infrastructure.BooksKeys;

/// <summary>
/// Fallback for systems without DPAPI (Linux/server): the machine copy is a
/// plain key file protected by owner-only file permissions (chmod 600). The
/// vault re-wrap applies in exactly the same way once a vault exists.
/// [Inferred] File.SetUnixFileMode is the .NET 8 API for POSIX permissions.
/// </summary>
public sealed class FileBooksKeyStore : BooksKeyStoreBase
{
    public FileBooksKeyStore(string keyFilePath, Func<EncryptedFileVault?> vault) : base(keyFilePath, vault)
    {
    }

    protected override void WriteMachineFile(string path, byte[] key)
    {
        File.WriteAllBytes(path, key);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    protected override byte[] ReadMachineFile(string path) => File.ReadAllBytes(path);
}
