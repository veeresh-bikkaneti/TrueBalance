namespace Application.Interfaces;

/// <summary>
/// The key that opens the encrypted books database. While the books are locked
/// the key is unavailable, so opening the store fails with the vault's
/// "Unlock the books first." error.
/// </summary>
public interface IBooksKeyStore
{
    /// <summary>The raw database key, or null while the books are locked or unavailable.</summary>
    byte[]? GetKey();

    /// <summary>
    /// Called once the vault has its data key: the books key is sealed with the
    /// vault key and the machine-wrapped copy on disk is deleted.
    /// </summary>
    void RewrapWithVault();

    /// <summary>Drops the key from memory. Called when the books are locked.</summary>
    void Forget();
}
