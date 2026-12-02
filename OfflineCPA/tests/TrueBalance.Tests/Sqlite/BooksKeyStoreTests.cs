using Application.Interfaces;
using Application.Uploads;
using Infrastructure.BooksKeys;
using Infrastructure.Options;
using Infrastructure.Vault;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Sqlite;

public sealed class BooksKeyStoreTests : SqliteStoreTestBase
{
    private const string Passphrase = "fake passphrase for tests";

    private (EncryptedFileVault Vault, DpapiBooksKeyStore Keys) NewVaultAndKeys()
    {
        var uploads = Directory.CreateDirectory(Path.Combine(Root, "uploads")).FullName;
        var vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = uploads }));
        var keys = new DpapiBooksKeyStore(BooksKeyPath, () => vault);
        return (vault, keys);
    }

    // Contract item 10f: creating the vault removes the DPAPI-wrapped key file.
    [Fact]
    public async Task Creating_the_vault_rewraps_the_books_key_and_deletes_the_dpapi_file()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // DPAPI exists only on Windows; the Linux CI runs the file-key path instead.
        }

        var (vault, keys) = NewVaultAndKeys();
        var key = keys.GetKey();
        Assert.NotNull(key);
        Assert.True(File.Exists(BooksKeyPath + ".machine"));

        // The machine copy is DPAPI-wrapped, not the plain key.
        var wrapped = File.ReadAllBytes(BooksKeyPath + ".machine");
        Assert.False(wrapped.AsSpan().SequenceEqual(key));

        await vault.UnlockAsync(Passphrase); // creates the vault and opens it
        keys.RewrapWithVault();

        Assert.False(File.Exists(BooksKeyPath + ".machine"), "the DPAPI copy must be deleted after the re-wrap");
        Assert.True(File.Exists(BooksKeyPath + ".vault"));

        // Locked: no key. Unlocked again: the same key returns.
        vault.Lock();
        keys.Forget();
        Assert.Null(keys.GetKey());

        await vault.UnlockAsync(Passphrase);
        var again = keys.GetKey();
        Assert.NotNull(again);
        Assert.True(again.AsSpan().SequenceEqual(key), "the vault-sealed key must be the same key");
    }

    // Contract item 10e: while the books are locked, opening the database gives
    // the existing "Unlock the books first." error; unlocking brings it back.
    // Fix item 2: one test body, two adapters — file keys run everywhere,
    // DPAPI keys run on Windows.
    [Fact]
    public async Task Locking_the_books_makes_the_database_unavailable_until_the_vault_unlocks_with_file_keys()
    {
        var uploads = Directory.CreateDirectory(Path.Combine(Root, "uploads")).FullName;
        var vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = uploads }));
        var keys = new FileBooksKeyStore(BooksKeyPath, () => vault);
        await Locking_makes_the_database_unavailable_until_unlock(vault, keys);
    }

    [Fact]
    public async Task Locking_the_books_makes_the_database_unavailable_until_the_vault_unlocks_with_dpapi_keys()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // DPAPI exists only on Windows.
        }

        var (vault, keys) = NewVaultAndKeys();
        await Locking_makes_the_database_unavailable_until_unlock(vault, keys);
    }

    private async Task Locking_makes_the_database_unavailable_until_unlock(
        EncryptedFileVault vault, BooksKeyStoreBase keys)
    {
        using var provider = Provider(keys);

        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            db.AddRange(LedgerTestData.YearPeriod(), LedgerTestData.Checking(), LedgerTestData.Expense());
            await db.SaveChangesAsync();
            Assert.Equal(2, await db.Accounts.CountAsync());
        }

        // The existing lock flow: the vault drops its key, the books key follows.
        await vault.UnlockAsync(Passphrase);
        keys.RewrapWithVault();
        vault.Lock();
        keys.Forget();
        SqliteConnection.ClearAllPools();

        using (var scope = new Scope(provider))
        {
            var locked = Assert.Throws<VaultLockedException>(() => scope.Db);
            Assert.Equal("Unlock the books first.", locked.Message);
        }

        await vault.UnlockAsync(Passphrase);
        using (var scope = new Scope(provider))
        {
            var db = scope.Db;
            Assert.Equal(2, await db.Accounts.CountAsync());
        }
    }

    // Fix item 5: when the setup re-wrap failed, the machine copy may open the
    // books only while the vault is unlocked; the unlock finishes the seal.
    [Fact]
    public async Task A_failed_setup_rewrap_yields_no_key_while_locked_and_the_seal_finishes_on_unlock()
    {
        var uploads = Directory.CreateDirectory(Path.Combine(Root, "uploads")).FullName;
        var vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = uploads }));
        var inner = new FileBooksKeyStore(BooksKeyPath, () => vault);
        var keys = new FailingRewrapStore(inner);

        var key = keys.GetKey();
        Assert.NotNull(key);
        Assert.True(File.Exists(BooksKeyPath + ".machine"));

        await vault.UnlockAsync(Passphrase); // creates the vault and opens it
        Assert.Throws<IOException>(() => keys.RewrapWithVault()); // the setup re-wrap failed
        Assert.True(File.Exists(BooksKeyPath + ".machine"), "the machine copy survives the failed re-wrap");

        vault.Lock();
        keys.Forget();
        Assert.Null(keys.GetKey()); // locked: the machine copy no longer opens the books

        await vault.UnlockAsync(Passphrase);
        keys.FailRewrap = false;
        keys.RewrapWithVault(); // what the unlock route does

        Assert.True(File.Exists(BooksKeyPath + ".vault"), "the seal landed");
        Assert.False(File.Exists(BooksKeyPath + ".machine"), "the machine copy is gone");
        var again = keys.GetKey();
        Assert.NotNull(again);
        Assert.True(again.AsSpan().SequenceEqual(key), "the sealed key is the same key");
    }

    private sealed class FailingRewrapStore : IBooksKeyStore
    {
        private readonly BooksKeyStoreBase _inner;

        public FailingRewrapStore(BooksKeyStoreBase inner)
        {
            _inner = inner;
        }

        public bool FailRewrap { get; set; } = true;

        public byte[]? GetKey() => _inner.GetKey();

        public void RewrapWithVault()
        {
            if (FailRewrap)
            {
                throw new IOException("fake disk-full during the seal");
            }

            _inner.RewrapWithVault();
        }

        public void Forget() => _inner.Forget();
    }

    // Fix round 2, key-file race: the machine file can appear between GetKey's
    // existence check and the write; the key that is on disk must win.
    [Fact]
    public void A_key_file_appearing_between_the_check_and_the_write_wins()
    {
        var otherProcessKey = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var keys = new RacedBooksKeyStore(BooksKeyPath, otherProcessKey);

        var key = keys.GetKey();

        Assert.NotNull(key);
        Assert.True(key.AsSpan().SequenceEqual(otherProcessKey),
            "the store must hand back the key read from the file, not the one it rolled");
    }

    private sealed class RacedBooksKeyStore : BooksKeyStoreBase
    {
        private readonly byte[] _otherProcessKey;

        public RacedBooksKeyStore(string keyFilePath, byte[] otherProcessKey)
            : base(keyFilePath, () => null) => _otherProcessKey = otherProcessKey;

        // The other process lands its key file between GetKey's existence
        // check and this store's write.
        protected override void WriteMachineFile(string path, byte[] key)
            => File.WriteAllBytes(path, _otherProcessKey);

        protected override byte[] ReadMachineFile(string path) => File.ReadAllBytes(path);
    }
}
