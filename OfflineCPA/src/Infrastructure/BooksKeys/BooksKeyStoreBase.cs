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
                _key = File.Exists(_machineFile) ? ReadMachineFile(_machineFile) : CreateAndStore();
            }

            return _key.ToArray();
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
        return key;
    }
}
