namespace Application.Interfaces;

/// <summary>Seals a small value with the vault's data key. The associated id is authenticated with it.</summary>
public interface ISecretCipher
{
    byte[] Seal(Guid associatedId, byte[] plaintext);

    byte[] Open(Guid associatedId, byte[] sealedBytes);
}
