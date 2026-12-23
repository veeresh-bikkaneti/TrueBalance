using System.Security.Cryptography;
using Application.Interfaces;
using Application.Uploads;
using Infrastructure.Vault;

namespace Infrastructure.BooksKeys;

/// <summary>
/// The books database key on disk. Before a vault exists it is wrapped with a
/// machine-only protection (see the derived classes); once the vault has its
/// data key it is sealed with that key and the machine copy is deleted. The
/// raw key lives in memory only while the books are unlocked.
/// </summary>
public abstract class BooksKeyStoreBase : IBooksKeyStore
{
    private const int KeyLengthBytes = 32;
    private readonly object _gate = new();
    private readonly string _machineFile;
    private readonly string _vaultFile;
    private readonly Func<EncryptedFileVault?> _vault;
    private byte[]? _key;

    protected BooksKeyStoreBase(string keyFilePath, Func<EncryptedFileVault?> vault)
    {
        _machineFile = keyFilePath + ".machine";
        _vaultFile = keyFilePath + ".vault";
        _vault = vault;
    }

    /// <summary>Writes the machine copy of the key, before any vault exists.</summary>
    protected abstract void WriteMachineFile(string path, byte[] key);

    /// <summary>Reads the machine copy of the key back.</summary>
    protected abstract byte[] ReadMachineFile(string path);

    public byte[]? GetKey()
    {
        lock (_gate)
        {
            if (_key is not null)
            {
                return _key.ToArray();
            }

            if (File.Exists(_vaultFile))
            {
                var vault = _vault();
                if (vault is not { Unlocked: true })
                {
                    return null; // the books are locked
                }

                try
                {
                    _key = vault.OpenWithVaultKey(File.ReadAllBytes(_vaultFile));
                }
                catch (VaultException)
                {
                    return null;
                }
            }
            else
            {
                var vault = _vault();
                if (vault is { Created: true })
                {
                    // A vault exists but its seal never landed (the setup
                    // re-wrap failed). The machine copy may open the books
                    // only while the vault is unlocked, and the seal is
                    // finished right then; while the vault is locked there is
                    // no key at all.
                    if (vault is not { Unlocked: true } || !File.Exists(_machineFile))
                    {
                        return null;
                    }

                    _key = ReadMachineFile(_machineFile);
                    try
                    {
                        // The same seal RewrapWithVault writes, done inline so
                        // the two calls cannot race each other on the temp file.
                        var temporary = _vaultFile + ".tmp";
                        File.WriteAllBytes(temporary, vault.SealWithVaultKey(_key.ToArray()));
                        File.Move(temporary, _vaultFile, overwrite: true);
                        File.Delete(_machineFile);
                    }
                    catch (Exception e) when (e is IOException or VaultException)
                    {
                        // Still unlocked, so the books may open; the seal is
                        // retried on the next unlock.
                    }
                }
                else
                {
                    _key = File.Exists(_machineFile) ? ReadMachineFile(_machineFile) : CreateAndStore();
                }
            }

            return _key.ToArray();
        }
    }

    /// <summary>
    /// Seals a books key the caller already holds with the vault's current data key.
    /// Rotation calls this after the data key has changed, so the sealed copy matches the new key.
    /// </summary>
    public void SealWithCurrentVault(byte[] plainKey)
    {
        lock (_gate)
        {
            var vault = _vault() ?? throw new VaultLockedException();
            if (vault is not { Unlocked: true })
            {
                throw new VaultLockedException();
            }

            var temporary = _vaultFile + ".tmp";
            File.WriteAllBytes(temporary, vault.SealWithVaultKey(plainKey));
            File.Move(temporary, _vaultFile, overwrite: true);
            if (File.Exists(_machineFile))
            {
                File.Delete(_machineFile);
            }

            _key = plainKey.ToArray();
        }
    }

    public void RewrapWithVault()
    {
        lock (_gate)
        {
            if (File.Exists(_vaultFile))
            {
                return; // already sealed with the vault key
            }

            var key = GetKey() ?? throw new VaultLockedException();
            if (File.Exists(_vaultFile))
            {
                return; // GetKey finished the seal on the way (a failed re-wrap was retried)
            }

            var vault = _vault() ?? throw new VaultLockedException();

            var temporary = _vaultFile + ".tmp";
            File.WriteAllBytes(temporary, vault.SealWithVaultKey(key));
            File.Move(temporary, _vaultFile);
            File.Delete(_machineFile);
        }
    }

    public void Forget()
    {
        lock (_gate)
        {
            if (_key is null)
            {
                return;
            }

            CryptographicOperations.ZeroMemory(_key);
            _key = null;
            // No pooled connection built on this key may outlive the lock.
            global::Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }
    }

    private byte[] CreateAndStore()
    {
        var key = RandomNumberGenerator.GetBytes(KeyLengthBytes);
        WriteMachineFile(_machineFile, key);

        // Another process may have created the machine file between the
        // existence check in GetKey and the write; every store must use the
        // key that is actually on disk, not the one rolled here.
        return ReadMachineFile(_machineFile);
    }
}
