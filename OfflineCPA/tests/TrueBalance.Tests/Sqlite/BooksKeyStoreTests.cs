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
    [Fact]
    public async Task Locking_the_books_makes_the_database_unavailable_until_the_vault_unlocks()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // DPAPI exists only on Windows; the Linux CI runs the file-key path instead.
        }

        var (vault, keys) = NewVaultAndKeys();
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
}
