using System.Security.Cryptography;
using Infrastructure.Vault;

namespace Infrastructure.BooksKeys;

/// <summary>
/// Windows adapter: the machine copy is wrapped with DPAPI at CurrentUser scope,
/// so only this Windows user on this machine can unwrap it. Once the vault has
/// its data key the books key is sealed with that instead and the DPAPI copy is
/// deleted. ProtectedData.Protect/Unprotect, DataProtectionScope.CurrentUser:
/// https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata.protect
/// "The result can be decrypted only by the same current user." [High 2/2]
/// </summary>
public sealed class DpapiBooksKeyStore : BooksKeyStoreBase
{
    public DpapiBooksKeyStore(string keyFilePath, Func<EncryptedFileVault?> vault) : base(keyFilePath, vault)
    {
    }

    protected override void WriteMachineFile(string path, byte[] key)
        => File.WriteAllBytes(path, ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser));

    protected override byte[] ReadMachineFile(string path)
        => ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
}
