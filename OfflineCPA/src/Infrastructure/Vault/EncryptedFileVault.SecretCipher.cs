using System.Text;
using Application.Interfaces;
using Application.Uploads;

namespace Infrastructure.Vault;

public sealed partial class EncryptedFileVault : ISecretCipher
{
    // AES-256-GCM. SP 800-38D §5.2.1.1 recommends a 96-bit IV, and §5.2.1.2
    // allows a 128-bit tag, the longest of the five general lengths.
    // https://nvlpubs.nist.gov/nistpubs/Legacy/SP/nistspecialpublication800-38d.pdf
    // .NET's AesGcm constructor takes that tag size. This vault uses a 12-byte nonce.
    // https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm.-ctor?view=net-8.0
    // [High 2/2]

    public byte[] Seal(Guid associatedId, byte[] plaintext)
    {
        var key = Key();
        return Seal(key, Associated(associatedId), plaintext);
    }

    public byte[] Open(Guid associatedId, byte[] sealedBytes)
    {
        var key = Key();
        try
        {
            return Open(key, Associated(associatedId), sealedBytes);
        }
        catch (VaultException)
        {
            throw new VaultException("A stored secret could not be opened.");
        }
    }

    private static string Associated(Guid id) => "vendor:" + id.ToString("N");
}
