using System.IO;
using Infrastructure.Vault;

namespace Infrastructure.BooksKeys;

/// <summary>
/// Fallback for systems without DPAPI (Linux/server): the machine copy is a
/// plain key file protected by owner-only file permissions (chmod 600), set
/// on the file as it is created, so it is never briefly readable by others
/// [High 1/1: FileStreamOptions.UnixCreateMode is the creation-time POSIX
/// mode on .NET 8, learn.microsoft.com/en-us/dotnet/api/system.io.filestreamoptions.unixcreatemode].
/// The vault re-wrap applies in exactly the same way once a vault exists.
/// </summary>
public sealed class FileBooksKeyStore : BooksKeyStoreBase
{
    public FileBooksKeyStore(string keyFilePath, Func<EncryptedFileVault?> vault) : base(keyFilePath, vault)
    {
    }

    protected override void WriteMachineFile(string path, byte[] key)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        try
        {
            using var stream = new FileStream(path, options);
            stream.Write(key);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another process created the key file first; theirs wins, and the
            // owner-only mode is re-asserted since this call did not create it.
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }

    protected override byte[] ReadMachineFile(string path) => File.ReadAllBytes(path);
}
