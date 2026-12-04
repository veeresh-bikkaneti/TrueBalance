using Application.Backups;
using Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Infrastructure.Pii;

/// <summary>
/// The backup feature's view of the host's fingerprint key store: the same store
/// the masker uses (DPAPI-wrapped on desktop, plain local file elsewhere), so a
/// key read at backup time can be written back at restore time on any computer.
/// </summary>
public sealed class FingerprintKeyStoreAdapter(IOptions<PiiOptions> options, IBackupPaths paths) : IFingerprintKeyStore
{
    public byte[] ReadRaw() => options.Value.ProtectKeyFile
        ? DpapiFingerprintKeyStore.ReadRaw(paths.FingerprintKeyFile)
        : LocalFingerprintKeyStore.ReadRaw(paths.FingerprintKeyFile);

    public void WriteRaw(byte[] key)
    {
        if (options.Value.ProtectKeyFile)
        {
            DpapiFingerprintKeyStore.Write(paths.FingerprintKeyFile, key);
        }
        else
        {
            LocalFingerprintKeyStore.Write(paths.FingerprintKeyFile, key);
        }
    }
}
