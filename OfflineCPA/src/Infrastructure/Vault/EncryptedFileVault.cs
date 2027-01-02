using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Interfaces;
using Application.Uploads;
using Infrastructure.Options;
using Microsoft.Extensions.Options;

[assembly: InternalsVisibleTo("TrueBalance.Tests")]

namespace Infrastructure.Vault;

/// <summary>
/// The document vault. Each file is sealed with AES-256-GCM under a data key.
/// The settings file holds that key sealed by a key derived from the owner's
/// passphrase. The plain data key lives only in this object's memory, so a restart
/// locks the vault again.
/// </summary>
public sealed partial class EncryptedFileVault : IDocumentVault, IVaultControl
{
    private const string SettingsFile = "vault.json";
    private const string Sealed = ".enc";
    private const string Kdf = "PBKDF2-HMAC-SHA256";
    // Authenticated with the wrapped key. No stored document can have this name.
    private const string PassphraseWrap = SettingsFile + ":passphrase";
    private const string RecoveryWrap = SettingsFile + ":recovery";
    private const string WrongPassphrase = "That passphrase does not open the books.";
    private const string Damaged = "The vault settings file is damaged. Restore it from a backup.";
    private const int Iterations = 600_000;
    private const int MinPassphraseLength = 12;
    private const int MaxOriginalNameLength = 200;

    private readonly UploadOptions _options;
    private readonly string _root;
    private readonly SemaphoreSlim _unlocking = new(1, 1);
    private byte[]? _key;

    public EncryptedFileVault(IOptions<UploadOptions> options)
    {
        _options = options.Value;
        _root = Path.GetFullPath(_options.Directory);
        Directory.CreateDirectory(_root);
    }

    private sealed record KeyWrap(byte[] Salt, byte[] SealedKey);

    // Version 1 has Salt and Check. Version 2 has Passphrase, and Recovery once a code is made.
    private sealed record VaultSettings(
        int Version, string Kdf, int Iterations,
        byte[]? Salt = null, byte[]? Check = null,
        KeyWrap? Passphrase = null, KeyWrap? Recovery = null);

    public bool IsUnlocked => _key is not null;

    public async Task<int> UnlockAsync(string passphrase, CancellationToken cancellationToken = default)
    {
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(_root, SettingsFile);
            var key = File.Exists(path)
                ? await OpenAndUpgradeAsync(path, passphrase, cancellationToken)
                : await CreateAsync(path, passphrase, cancellationToken);
            return await OpenWithAsync(key, cancellationToken);
        }
        finally
        {
            _unlocking.Release();
        }
    }

    public async Task ChangePassphraseAsync(string currentPassphrase, string newPassphrase, CancellationToken cancellationToken = default)
    {
        RequireLongEnough(newPassphrase);
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(_root, SettingsFile);
            if (!File.Exists(path))
            {
                throw new VaultException(WrongPassphrase);
            }

            var (settings, dataKey) = await OpenAsync(path, currentPassphrase, cancellationToken);
            await WriteSettingsAsync(path, Rewrap(settings, dataKey, newPassphrase), cancellationToken);
        }
        finally
        {
            _unlocking.Release();
        }
    }

    public async Task<string> CreateRecoveryCodeAsync(string passphrase, CancellationToken cancellationToken = default)
    {
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            Key(); // Unlocked only, and the passphrase is asked for again.
            var path = Path.Combine(_root, SettingsFile);
            var (settings, dataKey) = File.Exists(path) ? await OpenAsync(path, passphrase, cancellationToken) : default;
            if (settings is not { Version: 2 })
            {
                throw new VaultException(Damaged);
            }

            // 128 random bits as eight groups of four, to write down by hand.
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var recovery = Wrap(dataKey, code, settings.Iterations, RecoveryWrap);
            await WriteSettingsAsync(path, settings with { Recovery = recovery }, cancellationToken);
            return string.Join('-', code.Chunk(4).Select(group => new string(group)));
        }
        finally
        {
            _unlocking.Release();
        }
    }

    public async Task<int> RecoverAsync(string recoveryCode, string newPassphrase, CancellationToken cancellationToken = default)
    {
        RequireLongEnough(newPassphrase);
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(_root, SettingsFile);
            if (!File.Exists(path))
            {
                throw new VaultException(WrongPassphrase);
            }

            var settings = await ReadSettingsAsync(path, cancellationToken);
            if (settings is not { Version: 2, Recovery: not null })
            {
                throw new VaultException(WrongPassphrase);
            }

            if (settings.Recovery is not { Salt.Length: >= 16, SealedKey: not null })
            {
                throw new VaultException(Damaged);
            }

            // People type the code by hand, so case, dashes and spaces do not matter.
            var code = new string((recoveryCode ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
            var dataKey = Unwrap(settings.Recovery, code, settings.Iterations, RecoveryWrap);
            await WriteSettingsAsync(path, Rewrap(settings, dataKey, newPassphrase) with { Recovery = null }, cancellationToken);
            return await OpenWithAsync(dataKey, cancellationToken);
        }
        finally
        {
            _unlocking.Release();
        }
    }

    /// <summary>Puts the finished temporary settings file in place. A test swaps it to act out a crash.</summary>
    internal Action<string, string, bool> Replace { get; set; } = (from, to, overwrite) => File.Move(from, to, overwrite);

    public async Task<StoredUpload> SaveAsync(
        Stream content,
        long length,
        string originalFileName,
        string? contentType,
        CancellationToken cancellationToken = default)
    {
        var key = Key();
        if (length <= 0)
        {
            throw new InvalidUploadException("The uploaded file is empty.");
        }

        if (length > _options.MaxBytes)
        {
            throw TooLarge();
        }

        var safeOriginalName = SanitizeFileName(originalFileName);
        var extension = Path.GetExtension(safeOriginalName).ToLowerInvariant();

        if (!_options.AllowedExtensions.Contains(extension))
        {
            throw new InvalidUploadException($"File extension '{extension}' is not allowed. Allowed: {string.Join(", ", _options.AllowedExtensions)}.");
        }

        if (!string.IsNullOrEmpty(contentType) && !_options.AllowedContentTypes.Contains(contentType.ToLowerInvariant()))
        {
            throw new InvalidUploadException($"Content type '{contentType}' is not allowed.");
        }

        // Read into memory so no plain copy reaches the disk. The declared length is not trusted.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > _options.MaxBytes)
            {
                throw TooLarge();
            }

            buffer.Write(chunk, 0, read);
        }

        var id = Guid.NewGuid();
        var name = id.ToString("N") + extension;
        var plain = buffer.ToArray();
        var fullPath = await WriteSealedAsync(key, name, plain, cancellationToken);
        return new StoredUpload(id, name, safeOriginalName, extension, plain.Length, fullPath);
    }

    /// <summary>Deletes the sealed copy under each allow-listed extension, the same rule as a purge of one document.</summary>
    public Task DeleteAsync(Guid documentId, CancellationToken cancellationToken = default) =>
        PurgeOriginalsAsync(new[] { documentId }, cancellationToken);

    public async Task<Stream?> OpenReadAsync(Guid documentId, string extension, CancellationToken cancellationToken = default)
    {
        var key = Key();
        // Only allow-listed extensions, so a stored value cannot steer the path.
        if (!_options.AllowedExtensions.Contains(extension))
        {
            return null;
        }

        var name = documentId.ToString("N") + extension;
        var path = Path.Combine(_root, name + Sealed);
        return File.Exists(path)
            ? new MemoryStream(Open(key, name, await File.ReadAllBytesAsync(path, cancellationToken)), writable: false)
            : null;
    }

    /// <summary>
    /// BG-010: only the documents the caller names, so one year's purge cannot take another year's
    /// originals with it. Each document is looked for under the allow-listed extensions only.
    /// </summary>
    public Task<int> PurgeOriginalsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken = default)
    {
        Key();
        var deleted = 0;
        foreach (var documentId in documentIds)
        {
            foreach (var extension in _options.AllowedExtensions)
            {
                var path = Path.Combine(_root, documentId.ToString("N") + extension + Sealed);
                if (!File.Exists(path))
                {
                    continue;
                }

                File.Delete(path);
                deleted++;
            }
        }

        return Task.FromResult(deleted);
    }

    /// <summary>
    /// BG-242: the documents whose sealed file is still in the vault. Names only — no key is
    /// needed, so the purge preview can ask while the vault is locked. Only sealed files
    /// count, because only those a purge can delete.
    /// </summary>
    public Task<IReadOnlyCollection<Guid>> StoredDocumentIdsAsync(CancellationToken cancellationToken = default)
    {
        var ids = new HashSet<Guid>();
        foreach (var file in Directory.EnumerateFiles(_root, "*" + Sealed))
        {
            var name = Path.GetFileName(file)[..^Sealed.Length];
            if (_options.AllowedExtensions.Contains(Path.GetExtension(name))
                && Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out var id))
            {
                ids.Add(id);
            }
        }

        return Task.FromResult<IReadOnlyCollection<Guid>>(ids);
    }

    internal static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\0', '_'));
        name = new string(name.Select(c => char.IsControl(c) ? '_' : c).ToArray());

        if (name.Length > MaxOriginalNameLength)
        {
            name = name[^MaxOriginalNameLength..];
        }

        return string.IsNullOrWhiteSpace(name) ? "file" : name;
    }

    /// <summary>Seals any plain upload left behind, then keeps the data key in memory.</summary>
    private async Task<int> OpenWithAsync(byte[] dataKey, CancellationToken ct)
    {
        var encrypted = await EncryptExistingUploadsAsync(dataKey, ct);
        _key = dataKey;
        return encrypted;
    }

    private byte[] Key() => _key ?? throw new VaultLockedException();

    private InvalidUploadException TooLarge() =>
        new($"The uploaded file exceeds the {_options.MaxBytes / (1024 * 1024)} MB size limit.");

    /// <summary>True for a generated document name, sealed or not. The settings file never matches.</summary>
    private bool IsDocument(string fileName)
    {
        var name = fileName.EndsWith(Sealed, StringComparison.Ordinal) ? fileName[..^Sealed.Length] : fileName;
        return _options.AllowedExtensions.Contains(Path.GetExtension(name))
            && Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out _);
    }

    private async Task<byte[]> CreateAsync(string path, string passphrase, CancellationToken ct)
    {
        if (Directory.EnumerateFiles(_root, "*" + Sealed).Any())
        {
            throw new VaultException("Encrypted documents exist but the vault settings file is missing. Restore it from a backup.");
        }

        RequireLongEnough(passphrase);
        var dataKey = RandomNumberGenerator.GetBytes(32);
        await WriteSettingsAsync(path, Rewrap(new VaultSettings(2, Kdf, Iterations), dataKey, passphrase), ct, overwrite: false);
        return dataKey;
    }

    /// <summary>
    /// A version 1 vault sealed its files with the passphrase key itself. That key
    /// becomes the data key, so no document is encrypted again.
    /// </summary>
    private async Task<byte[]> OpenAndUpgradeAsync(string path, string passphrase, CancellationToken ct)
    {
        var (settings, dataKey) = await OpenAsync(path, passphrase, ct);
        if (settings.Version == 1)
        {
            await WriteSettingsAsync(path, Rewrap(settings, dataKey, passphrase), ct);
        }

        return dataKey;
    }

    private static async Task<VaultSettings> ReadSettingsAsync(string path, CancellationToken ct) =>
        ReadSettings(await File.ReadAllBytesAsync(path, ct));

    /// <summary>Parses a vault settings block from bytes; a backup carries its own copy of this file.</summary>
    private static VaultSettings ReadSettings(byte[] json)
    {
        VaultSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<VaultSettings>(json);
        }
        catch (JsonException)
        {
            throw new VaultException(Damaged);
        }

        var complete = settings is
            { Version: 1, Salt.Length: >= 16, Check: not null } or
            { Version: 2, Passphrase: { Salt.Length: >= 16, SealedKey: not null } };
        if (!complete || settings!.Kdf != Kdf || settings.Iterations < Iterations)
        {
            throw new VaultException(Damaged);
        }

        return settings;
    }

    private static async Task<(VaultSettings Settings, byte[] DataKey)> OpenAsync(string path, string passphrase, CancellationToken ct)
    {
        var settings = await ReadSettingsAsync(path, ct);
        if (settings.Version == 2)
        {
            return (settings, Unwrap(settings.Passphrase!, passphrase ?? string.Empty, settings.Iterations, PassphraseWrap));
        }

        // Version 1: the passphrase key is the data key, proved by the check field.
        var derived = Derive(passphrase ?? string.Empty, settings.Salt!, settings.Iterations);
        OpenOrRefuse(derived, SettingsFile, settings.Check!);
        return (settings, derived);
    }

    private static byte[] Unwrap(KeyWrap wrap, string secret, int iterations, string name) =>
        OpenOrRefuse(Derive(secret, wrap.Salt, iterations), name, wrap.SealedKey);

    /// <summary>A wrong passphrase and a wrong recovery code give the same message.</summary>
    private static byte[] OpenOrRefuse(byte[] key, string name, byte[] data)
    {
        try
        {
            return Open(key, name, data);
        }
        catch (VaultException)
        {
            throw new VaultException(WrongPassphrase);
        }
    }

    private static KeyWrap Wrap(byte[] dataKey, string secret, int iterations, string name)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return new KeyWrap(salt, Seal(Derive(secret, salt, iterations), name, dataKey));
    }

    /// <summary>Version 2 settings with the data key sealed under the passphrase and a new salt.</summary>
    private static VaultSettings Rewrap(VaultSettings settings, byte[] dataKey, string passphrase) =>
        settings with
        {
            Version = 2,
            Salt = null,
            Check = null,
            Passphrase = Wrap(dataKey, passphrase, settings.Iterations, PassphraseWrap)
        };

    /// <summary>Writes beside the old file, flushes to disk, then renames over it.</summary>
    private async Task WriteSettingsAsync(string path, VaultSettings settings, CancellationToken ct, bool overwrite = true)
    {
        var temporary = path + ".tmp";
        await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
        {
            await JsonSerializer.SerializeAsync(stream, settings, cancellationToken: ct);
            stream.Flush(flushToDisk: true);
        }

        Replace(temporary, path, overwrite);
    }

    private static void RequireLongEnough(string passphrase)
    {
        if (passphrase is null || passphrase.Length < MinPassphraseLength)
        {
            throw new VaultException($"Use a passphrase of at least {MinPassphraseLength} characters.");
        }
    }

    /// <summary>
    /// Seals each plain upload, proves it opens again, and only then deletes the
    /// plain copy. A second run finds nothing to do.
    /// </summary>
    private async Task<int> EncryptExistingUploadsAsync(byte[] key, CancellationToken ct)
    {
        var plainFiles = Directory.GetFiles(_root)
            .Where(f => !f.EndsWith(Sealed, StringComparison.Ordinal) && IsDocument(Path.GetFileName(f)))
            .ToList();
        foreach (var file in plainFiles)
        {
            var name = Path.GetFileName(file);
            var plain = await File.ReadAllBytesAsync(file, ct);
            var path = await WriteSealedAsync(key, name, plain, ct);
            if (!Open(key, name, await File.ReadAllBytesAsync(path, ct)).AsSpan().SequenceEqual(plain))
            {
                throw new VaultException("An encrypted file did not match its original. The original was kept.");
            }

            File.Delete(file);
        }

        return plainFiles.Count;
    }

    private async Task<string> WriteSealedAsync(byte[] key, string name, byte[] plain, CancellationToken ct)
    {
        var path = Path.Combine(_root, name + Sealed);
        // The temporary file holds ciphertext only.
        await File.WriteAllBytesAsync(path + ".tmp", Seal(key, name, plain), ct);
        File.Move(path + ".tmp", path, overwrite: true);
        return path;
    }

    private static byte[] Derive(string passphrase, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, iterations, HashAlgorithmName.SHA256, 32);

    // Layout: 12-byte nonce, 16-byte tag, ciphertext. The file name is authenticated,
    // so one sealed file cannot stand in for another.
    private static byte[] Seal(byte[] key, string name, byte[] plain)
    {
        var output = new byte[12 + 16 + plain.Length];
        RandomNumberGenerator.Fill(output.AsSpan(0, 12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(output.AsSpan(0, 12), plain, output.AsSpan(28), output.AsSpan(12, 16), Encoding.UTF8.GetBytes(name));
        return output;
    }

    private static byte[] Open(byte[] key, string name, byte[] data)
    {
        const string failed = "A stored document could not be decrypted.";
        if (data.Length < 28)
        {
            throw new VaultException(failed);
        }

        var plain = new byte[data.Length - 28];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, Encoding.UTF8.GetBytes(name));
        }
        catch (CryptographicException)
        {
            throw new VaultException(failed);
        }

        return plain;
    }

    /// <summary>True once a passphrase has been set. A restart does not clear it.</summary>
    public bool Created => File.Exists(Path.Combine(_root, SettingsFile));

    /// <summary>True while this process holds the data key.</summary>
    public bool Unlocked => IsUnlocked;

    /// <summary>Drops the data key. The books stay on disk, locked until the next unlock.</summary>
    public void Lock()
    {
        _unlocking.Wait();
        try
        {
            if (_key is null)
            {
                return;
            }

            CryptographicOperations.ZeroMemory(_key);
            _key = null;
        }
        finally
        {
            _unlocking.Release();
        }
    }

    // Books key sealing (slice M4): the same data key and AAD discipline as the
    // SecretCipher part, under a name no stored document can collide with.
    internal const string BooksKeyWrap = SettingsFile + ":books";

    /// <summary>The in-memory data key, while the vault is unlocked. Backups derive their key from it.</summary>
    public byte[] CurrentDataKey() => Key().ToArray();

    /// <summary>
    /// Opens the data key from a backup's own key-slot block (its copy of vault.json):
    /// the passphrase the books had on the backup day, or the recovery code valid then.
    /// A wrong secret gets the same message as a wrong passphrase.
    /// </summary>
    public static byte[] OpenKeySlots(byte[] settingsJson, string secret, bool recovery)
    {
        var settings = ReadSettings(settingsJson);
        if (settings.Version != 2)
        {
            throw new VaultException(Damaged);
        }

        var wrap = recovery ? settings.Recovery : settings.Passphrase;
        if (wrap is null)
        {
            throw new VaultException(WrongPassphrase);
        }

        // The key-slot block comes from a backup header nothing has authenticated yet:
        // bound the derivation settings before spending any work on them.
        if (settings.Kdf != Kdf
            || settings.Iterations is < 100_000 or > 10_000_000
            || wrap.Salt is null || wrap.Salt.Length < 16
            || wrap.SealedKey is null || wrap.SealedKey.Length == 0)
        {
            throw new VaultException(Damaged);
        }

        // People type a recovery code by hand, so case, dashes and spaces do not matter.
        var normalized = recovery
            ? new string((secret ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant()
            : secret ?? string.Empty;
        return Unwrap(wrap, normalized, settings.Iterations, recovery ? RecoveryWrap : PassphraseWrap);
    }

    /// <summary>Seals bytes with an explicit key under a wrap name; used for a backup's books key.</summary>
    public static byte[] SealWithKey(byte[] key, string name, byte[] plain) => Seal(key, name, plain);

    /// <summary>Opens bytes sealed with an explicit key under a wrap name; used for a backup's books key.</summary>
    public static byte[] OpenWithKey(byte[] key, string name, byte[] data) => Open(key, name, data);

    /// <summary>Seals the books database key with the vault's data key.</summary>
    public byte[] SealWithVaultKey(byte[] plaintext) => Seal(Key(), BooksKeyWrap, plaintext);

    /// <summary>Opens the books database key sealed with the vault's data key.</summary>
    public byte[] OpenWithVaultKey(byte[] sealedBytes) => Open(Key(), BooksKeyWrap, sealedBytes);

    /// <summary>Sets the first passphrase. Refuses a second one, and a passphrase under 12 characters.</summary>
    public async Task SetupAsync(string passphrase, CancellationToken cancellationToken = default)
    {
        RequireLongEnough(passphrase);
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(_root, SettingsFile);
            if (File.Exists(path))
            {
                throw new VaultException("The books already have a passphrase.");
            }

            var key = await CreateAsync(path, passphrase, cancellationToken);
            await OpenWithAsync(key, cancellationToken);
        }
        finally
        {
            _unlocking.Release();
        }
    }

    private const string JournalName = "rotation.json";
    private const string RotationNew = "rotation:new";
    private const string RotationOld = "rotation:old";

    /// <summary>Stops a rotation after this many files so a test can resume it. Not a product setting.</summary>
    internal int ThrowAfterSealedFiles { get; set; } = int.MaxValue;

    /// <summary>Idle, Rotating n of m, Verified, Old key retired, or Interrupted.</summary>
    public string RotationPhase
    {
        get
        {
            var journal = ReadJournal();
            if (journal is null || journal.Phase is "Idle")
            {
                return "Idle";
            }

            if (journal.Phase == "Rotating")
            {
                return $"Rotating {journal.Done} of {journal.Total}";
            }

            return journal.Phase == "Retired" ? "Old key retired" : journal.Phase;
        }
    }

    /// <summary>
    /// Lists plain files in the input folder's processed directory that have a sealed copy.
    /// Deletes a plain file only after that sealed copy opens and matches.
    /// One audit row per run.
    /// </summary>
    public async Task<PlainCopySweep> SweepProcessedOriginalsAsync(CancellationToken cancellationToken = default)
    {
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            var key = Key();
            var dir = Path.Combine(_root, "processed");
            if (!Directory.Exists(dir))
            {
                Audit("sweep");
                return new PlainCopySweep(0, "No plain files in processed have a sealed copy.");
            }

            var matched = 0;
            var removed = 0;
            foreach (var plainPath in Directory.GetFiles(dir))
            {
                if (plainPath.EndsWith(Sealed, StringComparison.Ordinal)
                    || plainPath.EndsWith(".old", StringComparison.Ordinal)
                    || plainPath.EndsWith(".new", StringComparison.Ordinal)
                    || plainPath.EndsWith(".tmp", StringComparison.Ordinal))
                {
                    continue;
                }

                var name = Path.GetFileName(plainPath);
                var sealedPath = FindSealed(name);
                if (sealedPath is null)
                {
                    continue;
                }

                matched++;
                byte[] opened;
                try
                {
                    opened = Open(key, name, await File.ReadAllBytesAsync(sealedPath, cancellationToken));
                }
                catch (VaultException)
                {
                    continue;
                }

                var plain = await File.ReadAllBytesAsync(plainPath, cancellationToken);
                if (!opened.AsSpan().SequenceEqual(plain))
                {
                    continue;
                }

                File.Delete(plainPath);
                removed++;
            }

            Audit("sweep");
            var noun = matched == 1 ? "file" : "files";
            var verb = matched == 1 ? "has" : "have";
            var removedVerb = removed == 1 ? "was" : "were";
            var sentence = matched == 0
                ? "No plain files in processed have a sealed copy."
                : $"{matched} plain {noun} in processed {verb} a sealed copy. {removed} {removedVerb} removed after the sealed copy opened.";
            return new PlainCopySweep(matched, sentence);
        }
        finally
        {
            _unlocking.Release();
        }
    }

    /// <summary>
    /// Re-seals every stored file under a new data key. The old key stays until every file
    /// opens with the new one. A later call on the same folder resumes; if the new key is
    /// gone, files go back to the old key.
    /// A recovery wrap holds the data key, so it is cleared. The old code would open the retired key.
    /// </summary>
    public async Task<string> RotateDataKeyAsync(string passphrase, CancellationToken cancellationToken = default)
    {
        RequireLongEnough(passphrase);
        await _unlocking.WaitAsync(cancellationToken);
        try
        {
            var settingsPath = Path.Combine(_root, SettingsFile);
            if (!File.Exists(settingsPath))
            {
                throw new VaultException(WrongPassphrase);
            }

            var (settings, settingsKey) = await OpenAsync(settingsPath, passphrase, cancellationToken);
            var sentence = "Data key rotated. Every sealed file opens. The old key is retired.";
            var journal = ReadJournal();
            byte[] newKey;
            byte[] oldKey;
            if (journal is { Phase: "Rotating" or "Interrupted" or "Verified" })
            {
                if (!TryUnwrap(journal, passphrase, out newKey!, out oldKey!))
                {
                    Rollback(journal);
                    _key = settingsKey;
                    Audit("rotate rolled back");
                    return "Rotation rolled back. Every file opens with the key it had before.";
                }
            }
            else
            {
                oldKey = settingsKey;
                newKey = RandomNumberGenerator.GetBytes(32);
                var files = SealedDocuments();
                var oldWrap = Wrap(oldKey, passphrase, Iterations, RotationOld);
                var newWrap = Wrap(newKey, passphrase, Iterations, RotationNew);
                journal = new RotationJournal
                {
                    Phase = "Rotating",
                    Done = 0,
                    Total = files.Count,
                    Order = files,
                    OldSalt = oldWrap.Salt,
                    OldWrapped = oldWrap.SealedKey,
                    NewSalt = newWrap.Salt,
                    NewWrapped = newWrap.SealedKey,
                };
                WriteJournal(journal);
            }

            if (journal!.Phase is "Rotating" or "Interrupted")
            {
                journal.Phase = "Rotating";
                WriteJournal(journal);
                for (var i = journal.Done; i < journal.Order.Count; i++)
                {
                    await ResealAsync(journal.Order[i], oldKey, newKey, cancellationToken);
                    journal.Done = i + 1;
                    WriteJournal(journal);
                    if (journal.Done >= ThrowAfterSealedFiles)
                    {
                        journal.Phase = "Interrupted";
                        WriteJournal(journal);
                        throw new InvalidOperationException("Rotation stopped after a sealed file.");
                    }
                }

                foreach (var name in journal.Order)
                {
                    Open(newKey, PlainName(name), await File.ReadAllBytesAsync(Path.Combine(_root, name), cancellationToken));
                }

                journal.Phase = "Verified";
                WriteJournal(journal);
            }

            if (journal.Phase == "Verified")
            {
                if (settings.Recovery is not null)
                {
                    sentence = "Data key rotated. Every sealed file opens. The old recovery code no longer works. Make a new one.";
                }

                await WriteSettingsAsync(
                    settingsPath,
                    Rewrap(settings, newKey, passphrase) with { Recovery = null },
                    cancellationToken);
                foreach (var name in journal.Order)
                {
                    var oldCopy = Path.Combine(_root, name + ".old");
                    if (File.Exists(oldCopy))
                    {
                        File.Delete(oldCopy);
                    }
                }

                journal.Phase = "Retired";
                journal.OldSalt = null;
                journal.OldWrapped = null;
                WriteJournal(journal);
                _key = newKey;
                Audit("rotate");
            }

            return sentence;
        }
        finally
        {
            _unlocking.Release();
        }
    }

    /// <summary>Breaks the stored new key so the next rotation cannot resume.</summary>
    internal void DamageRotationKey()
    {
        var journal = ReadJournal() ?? throw new InvalidOperationException("No rotation is in progress.");
        journal.NewWrapped = RandomNumberGenerator.GetBytes(48);
        WriteJournal(journal);
    }

    private string? FindSealed(string plainName)
    {
        var inRoot = Path.Combine(_root, plainName + Sealed);
        if (File.Exists(inRoot))
        {
            return inRoot;
        }

        var beside = Path.Combine(_root, "processed", plainName + Sealed);
        return File.Exists(beside) ? beside : null;
    }

    private List<string> SealedDocuments() =>
        Directory.GetFiles(_root, "*" + Sealed)
            .Select(path => Path.GetFileName(path)!)
            .Where(IsDocument)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

    private static string PlainName(string sealedFileName) =>
        sealedFileName.EndsWith(Sealed, StringComparison.Ordinal)
            ? sealedFileName[..^Sealed.Length]
            : sealedFileName;

    private async Task ResealAsync(string sealedFileName, byte[] oldKey, byte[] newKey, CancellationToken ct)
    {
        var path = Path.Combine(_root, sealedFileName);
        var plainName = PlainName(sealedFileName);
        var bytes = await File.ReadAllBytesAsync(path, ct);
        byte[] plain;
        try
        {
            plain = Open(newKey, plainName, bytes);
        }
        catch (VaultException)
        {
            plain = Open(oldKey, plainName, bytes);
        }

        var next = path + ".new";
        var sealedBytes = Seal(newKey, plainName, plain);
        await File.WriteAllBytesAsync(next, sealedBytes, ct);
        if (!Open(newKey, plainName, await File.ReadAllBytesAsync(next, ct)).AsSpan().SequenceEqual(plain))
        {
            File.Delete(next);
            throw new VaultException("A rotated file did not open.");
        }

        var oldCopy = path + ".old";
        if (!File.Exists(oldCopy))
        {
            File.Move(path, oldCopy);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }

        File.Move(next, path, overwrite: true);
    }

    private void Rollback(RotationJournal journal)
    {
        foreach (var name in journal.Order)
        {
            var current = Path.Combine(_root, name);
            var oldCopy = current + ".old";
            var newer = current + ".new";
            if (File.Exists(newer))
            {
                File.Delete(newer);
            }

            if (!File.Exists(oldCopy))
            {
                continue;
            }

            if (File.Exists(current))
            {
                File.Delete(current);
            }

            File.Move(oldCopy, current);
        }

        var path = Path.Combine(_root, JournalName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static bool TryUnwrap(RotationJournal journal, string passphrase, out byte[] newKey, out byte[] oldKey)
    {
        newKey = [];
        oldKey = [];
        if (journal.NewSalt is null || journal.NewWrapped is null || journal.OldSalt is null || journal.OldWrapped is null)
        {
            return false;
        }

        try
        {
            newKey = Unwrap(new KeyWrap(journal.NewSalt, journal.NewWrapped), passphrase, Iterations, RotationNew);
            oldKey = Unwrap(new KeyWrap(journal.OldSalt, journal.OldWrapped), passphrase, Iterations, RotationOld);
            return true;
        }
        catch (VaultException)
        {
            return false;
        }
    }

    private string JournalPath => Path.Combine(_root, JournalName);

    private RotationJournal? ReadJournal()
    {
        if (!File.Exists(JournalPath))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RotationJournal>(File.ReadAllBytes(JournalPath));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void WriteJournal(RotationJournal journal)
    {
        var temporary = JournalPath + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(journal));
        Replace(temporary, JournalPath, true);
    }

    private void Audit(string action)
    {
        File.AppendAllText(Path.Combine(_root, "audit.log"), action + Environment.NewLine);
    }

    private sealed class RotationJournal
    {
        public string Phase { get; set; } = "Idle";
        public int Done { get; set; }
        public int Total { get; set; }
        public byte[]? NewSalt { get; set; }
        public byte[]? NewWrapped { get; set; }
        public byte[]? OldSalt { get; set; }
        public byte[]? OldWrapped { get; set; }
        public List<string> Order { get; set; } = [];
    }
}

/// <summary>How many plain processed files had a sealed copy, and one sentence a person can read.</summary>
public sealed record PlainCopySweep(int Count, string Sentence);
