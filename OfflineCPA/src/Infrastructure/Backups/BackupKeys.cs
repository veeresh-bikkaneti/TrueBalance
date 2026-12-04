using Application.Backups;
using Infrastructure.Vault;

namespace Infrastructure.Backups;

/// <summary>Key access for backups, through the vault's existing key-slot code — no second derivation.</summary>
public sealed class BackupKeys(EncryptedFileVault vault) : IBackupKeys
{
    public byte[] GetDataKey() => vault.CurrentDataKey();

    public byte[] OpenKeySlots(byte[] vaultJson, string secret, bool recovery) =>
        EncryptedFileVault.OpenKeySlots(vaultJson, secret, recovery);

    public byte[] OpenBooksKeySeal(byte[] dataKey, byte[] sealedBytes) =>
        EncryptedFileVault.OpenWithKey(dataKey, EncryptedFileVault.BooksKeyWrap, sealedBytes);

    public byte[] SealWithDataKey(byte[] dataKey, string purpose, byte[] plain) =>
        EncryptedFileVault.SealWithKey(dataKey, purpose, plain);

    public byte[] OpenWithDataKey(byte[] dataKey, string purpose, byte[] sealedBytes) =>
        EncryptedFileVault.OpenWithKey(dataKey, purpose, sealedBytes);
}
