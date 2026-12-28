using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Uploads;
using Application.Interfaces;
using Backend.Hosting;
using Microsoft.AspNetCore.Builder;
using Backend.Security;
using Infrastructure.BooksKeys;
using Infrastructure.Options;
using Infrastructure.Vault;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// Fix round, host level on the encrypted SQLite store: with the books
/// locked, every route answers the real "Unlock the books first." error
/// (item 3), and a Server-mode host with no connection string starts when a
/// vault exists and is locked (item 4).
/// </summary>
public sealed class LockedBooksHttpTests : SqliteStoreTestBase
{
    private const string Passphrase = "fake passphrase for tests";

    private static readonly string[] Routes =
    {
        "/api/reports/trial-balance", "/api/books/settings", "/api/imports",
    };

    private (WebApplication App, HttpClient Client) StartServerHost()
    {
        // No connection string means the encrypted SQLite store, exactly like
        // the README's development path; the empty override keeps a stray
        // local .env from choosing Postgres in this test.
        var args = new[]
        {
            "--contentRoot", Root,
            "--Uploads:Directory", Path.Combine(Root, "data", "user-assets"),
            // The folder watcher's default input directory (/app/data/input in a
            // container) is not writable on CI; keep it inside the test's sandbox.
            "--Bookkeeping:InputDirectory", Path.Combine(Root, "data", "input"),
            "--Exports:Directory", Path.Combine(Root, "data", "exports"),
            "--ConnectionStrings:DefaultConnection=",
        };
        var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
        app.StartAsync().GetAwaiter().GetResult();

        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        var token = app.Services.GetRequiredService<LaunchToken>();
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
        client.DefaultRequestHeaders.Add(LocalRequestGuardMiddleware.TokenHeader, token.Value);
        return (app, client);
    }

    private static async Task<string> UnlockBodyAsync(HttpClient client)
    {
        var unlock = await client.PostAsJsonAsync("/api/vault/unlock", new { passphrase = Passphrase });
        Assert.True(unlock.IsSuccessStatusCode, "the unlock must succeed");
        return await unlock.Content.ReadAsStringAsync();
    }

    // Fix item 3: every database route answers the same 400 the upload route
    // returns while the books are locked, and works again after the unlock.
    [Fact]
    public async Task Locked_books_answer_the_unlock_error_on_every_route_until_unlocked()
    {
        var (app, client) = StartServerHost();
        using (app)
        using (client)
        {
            // Step 1 runs before step 2: the books open from the machine key.
            var setup = await client.PostAsJsonAsync("/api/books/setup", new { kind = "household" });
            Assert.True(setup.IsSuccessStatusCode, "books setup must work before the vault exists");

            var vaultSetup = await client.PostAsJsonAsync("/api/vault/setup", new { passphrase = Passphrase });
            Assert.True(vaultSetup.IsSuccessStatusCode, "vault setup must work");
            var lockResult = await client.PostAsJsonAsync("/api/vault/lock", new { });
            Assert.True(lockResult.IsSuccessStatusCode, "locking must work");

            foreach (var route in Routes)
            {
                var locked = await client.GetAsync(route);
                Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
                var body = await locked.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("Unlock the books first.", body.GetProperty("error").GetString());
            }

            await UnlockBodyAsync(client);

            foreach (var route in Routes)
            {
                var unlocked = await client.GetAsync(route);
                Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
            }
        }
    }

    // Fix item 4: with no connection string and a created, locked vault, the
    // Server-mode host starts; only the books stay closed.
    [Fact]
    public async Task Server_mode_with_no_connection_string_starts_with_a_created_locked_vault()
    {
        var uploads = Directory.CreateDirectory(Path.Combine(Root, "data", "user-assets")).FullName;
        var vault = new EncryptedFileVault(Options.Create(new UploadOptions { Directory = uploads }));
        var keyPath = Path.Combine(Root, "data", "truebalance.bookskey");
        BooksKeyStoreBase keys = OperatingSystem.IsWindows()
            ? new DpapiBooksKeyStore(keyPath, () => vault)
            : new FileBooksKeyStore(keyPath, () => vault);

        Assert.NotNull(keys.GetKey()); // the machine copy, before any vault exists
        await vault.UnlockAsync(Passphrase); // creates the vault and opens it
        keys.RewrapWithVault(); // the books key is vault-sealed from now on
        vault.Lock();

        var (app, client) = StartServerHost();
        using (app)
        using (client)
        {
            var status = await client.GetFromJsonAsync<JsonElement>("/api/vault/status");
            Assert.True(status.GetProperty("created").GetBoolean(), "the pre-created vault is found");
            Assert.False(status.GetProperty("unlocked").GetBoolean(), "the vault is locked");
        }
    }
}
