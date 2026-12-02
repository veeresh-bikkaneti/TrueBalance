using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Application.Interfaces;
using Application.Uploads;
using Backend.Endpoints;
using Infrastructure.Options;
using Infrastructure.Throttle;
using Infrastructure.Vault;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Vault;

public sealed class VaultLockTests : IDisposable
{
    private const string Passphrase = "twelve chars!";
    private readonly string _root = Directory.CreateTempSubdirectory("tb-vault-lock-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private EncryptedFileVault NewVault() =>
        new(Microsoft.Extensions.Options.Options.Create(new UploadOptions { Directory = Path.Combine(_root, "uploads") }));

    [Fact]
    public async Task A_new_install_is_not_created_and_setup_then_lock_follow_the_rules()
    {
        var vault = NewVault();
        Assert.False(vault.Created);
        Assert.False(vault.Unlocked);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IVaultControl>(vault);
        builder.Services.AddSingleton<IWrongTryThrottle>(new WrongTryThrottle(new FakeClock()));
        new VaultEndpoints().AddServices(builder.Services);
        await using var app = builder.Build();
        new VaultEndpoints().Map(app);
        await app.StartAsync();
        var client = app.GetTestClient();

        var first = await Status(client);
        Assert.False(first.Created);
        Assert.False(first.Unlocked);

        var shortPass = await client.PostAsJsonAsync("/api/vault/setup", new { passphrase = "elevenchars" });
        Assert.Equal(HttpStatusCode.BadRequest, shortPass.StatusCode);
        Assert.Contains("at least 12", await shortPass.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.False((await Status(client)).Created);

        var setup = await client.PostAsJsonAsync("/api/vault/setup", new { passphrase = Passphrase });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var open = await Status(client);
        Assert.True(open.Created);
        Assert.True(open.Unlocked);

        var again = await client.PostAsJsonAsync("/api/vault/setup", new { passphrase = Passphrase });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("already have a passphrase", await again.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var locked = await client.PostAsync("/api/vault/lock", null);
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        var after = await Status(client);
        Assert.True(after.Created);
        Assert.False(after.Unlocked);
        Assert.False(vault.IsUnlocked);

        await Assert.ThrowsAsync<VaultLockedException>(() =>
            vault.SaveAsync(new MemoryStream([1]), 1, "note.csv", "text/csv"));
        Assert.Equal(0, await vault.UnlockAsync(Passphrase));
        Assert.True(vault.Unlocked);
    }

    [Fact]
    public void Program_does_not_map_vault_routes_itself()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OfflineCPA.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Backend", "Program.cs"));
        Assert.DoesNotContain("MapVaultEndpoints", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sealed_secret_uses_a_96_bit_nonce_and_128_bit_tag_and_rejects_another_id()
    {
        Assert.Equal(12, AesGcm.NonceByteSizes.MinSize);
        Assert.Equal(12, AesGcm.NonceByteSizes.MaxSize);
        Assert.InRange(16, AesGcm.TagByteSizes.MinSize, AesGcm.TagByteSizes.MaxSize);

        var vault = NewVault();
        await vault.SetupAsync(Passphrase);
        var plain = "123456789"u8.ToArray();
        var id = Guid.NewGuid();
        var sealedBytes = vault.Seal(id, plain);

        Assert.Equal(12 + 16 + plain.Length, sealedBytes.Length);
        Assert.Equal(plain, vault.Open(id, sealedBytes));
        Assert.Throws<VaultException>(() => vault.Open(Guid.NewGuid(), sealedBytes));

        vault.Lock();
        Assert.Throws<VaultLockedException>(() => vault.Seal(id, plain));
        Assert.Throws<VaultLockedException>(() => vault.Open(id, sealedBytes));
    }

    private static async Task<(bool Created, bool Unlocked)> Status(HttpClient client)
    {
        using var doc = JsonDocument.Parse(await client.GetStringAsync("/api/vault/status"));
        return (doc.RootElement.GetProperty("created").GetBoolean(), doc.RootElement.GetProperty("unlocked").GetBoolean());
    }
}
