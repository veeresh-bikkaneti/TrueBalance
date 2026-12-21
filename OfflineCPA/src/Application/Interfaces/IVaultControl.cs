namespace Application.Interfaces;

/// <summary>The owner's actions on the vault, apart from storing and reading documents.</summary>
public interface IVaultControl
{
    /// <summary>True once the vault settings file exists.</summary>
    bool Created { get; }

    /// <summary>True while the data key is in memory.</summary>
    bool Unlocked { get; }

    /// <summary>Drops the data key from memory. Stored books stay as they are.</summary>
    void Lock();

    /// <summary>Sets the first passphrase and opens the vault. Fails when a vault already exists.</summary>
    Task SetupAsync(string passphrase, CancellationToken cancellationToken = default);

    /// <summary>Opens the vault, creating it on first use, and seals any plain upload left behind.</summary>
    /// <returns>The number of plain files that were encrypted.</returns>
    Task<int> UnlockAsync(string passphrase, CancellationToken cancellationToken = default);

    /// <summary>Rewraps the data key under a new passphrase. No stored document changes.</summary>
    Task ChangePassphraseAsync(string currentPassphrase, string newPassphrase, CancellationToken cancellationToken = default);

    /// <summary>Makes a recovery code for the unlocked vault, given its passphrase. The code made before stops working.</summary>
    /// <returns>The code. It is not stored, so it cannot be read again.</returns>
    Task<string> CreateRecoveryCodeAsync(string passphrase, CancellationToken cancellationToken = default);

    /// <summary>Sets a new passphrase with the recovery code, which then stops working, and opens the vault.</summary>
    /// <returns>The number of plain files that were encrypted.</returns>
    Task<int> RecoverAsync(string recoveryCode, string newPassphrase, CancellationToken cancellationToken = default);

    /// <summary>
    /// BG-010: deletes the named stored documents and nothing else, so a purge names exactly the
    /// originals it was shown. Ledger entries and staged rows are untouched.
    /// </summary>
    /// <returns>The number of files deleted.</returns>
    Task<int> PurgeOriginalsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken = default);
}
