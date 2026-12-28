using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Interfaces;
using Application.Uploads;
using Domain.Ledger;
using Infrastructure;
using Infrastructure.Data.Sqlite;
using Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;

namespace Mobile.Bridge;

public sealed record BridgeRequest(string Id, string Method, string Path, string? Body);
public sealed record BridgeResponse(string Id, int Status, string Body);

/// <summary>
/// The phone's stand-in for the server: a small route table that calls the same use cases. No socket.
/// Spike scope: vault and books setup only, without the server's unlock throttle or restore checks yet.
/// </summary>
public sealed class Dispatcher
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly ServiceProvider _services;

    public Dispatcher(string dataFolder)
    {
        Directory.CreateDirectory(dataFolder);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddEncryptedSqliteStore(Path.Combine(dataFolder, "truebalance.db"));
        services.AddInfrastructureAdapterModules();
        services.Configure<UploadOptions>(o => o.Directory = Path.Combine(dataFolder, "user-assets"));
        services.Configure<PiiOptions>(o => o.FingerprintKeyPath = Path.Combine(dataFolder, "pii-fingerprint.key"));
        services.AddScoped<Application.Charts.GetBookSettings>();
        _services = services.BuildServiceProvider();
    }

    public async Task<string> HandleAsync(string message)
    {
        var request = JsonSerializer.Deserialize<BridgeRequest>(message, Json)!;
        int status;
        object body;
        try
        {
            using var scope = _services.CreateScope();
            (status, body) = await RouteAsync(scope.ServiceProvider, request);
        }
        catch (Exception ex) when (ex is VaultException or LedgerRuleException)
        {
            (status, body) = (400, new { error = ex.Message });
        }
        catch (Exception ex)
        {
            // Never the message: it could quote user data. The type is enough to find the fault.
            (status, body) = (500, new { error = "Something went wrong.", type = ex.GetBaseException().GetType().Name });
        }

        return JsonSerializer.Serialize(new BridgeResponse(request.Id, status, JsonSerializer.Serialize(body, Json)), Json);
    }

    private static async Task<(int, object)> RouteAsync(IServiceProvider sp, BridgeRequest request)
    {
        var vault = sp.GetRequiredService<IVaultControl>();
        T Read<T>() => JsonSerializer.Deserialize<T>(request.Body ?? "{}", Json)!;
        object Status() => new { created = vault.Created, unlocked = vault.Unlocked, rollbackIncomplete = false };

        var route = request.Method + " " + request.Path;
        if (route == "GET /vault/status") return (200, Status());
        if (route == "POST /echo") return (200, new { echo = request.Body });

        if (route is "POST /vault/setup" or "POST /vault/unlock")
        {
            var passphrase = Read<Passphrase>().Value;
            if (route == "POST /vault/setup")
            {
                // Setup seals a books key that already exists (the server makes it on first open). Without one the books can never open.
                if (!vault.Created) sp.GetRequiredService<IBooksKeyStore>().GetKey();
                await vault.SetupAsync(passphrase);
            }
            else await vault.UnlockAsync(passphrase);
            sp.GetService<IBooksKeyStore>()?.RewrapWithVault();
            return (200, Status());
        }

        // Opening the database first would leave the books key raw on disk, so books routes wait for the vault.
        if (!vault.Unlocked) return (400, new { error = "Unlock the books first." });

        if (route == "GET /books/settings")
            return (200, await sp.GetRequiredService<Application.Charts.GetBookSettings>().ExecuteAsync());
        if (route == "POST /books/setup")
        {
            var setup = Read<BooksSetup>();
            var added = await sp.GetRequiredService<IChartOfAccountsSeeder>().SeedAsync(setup.Kind, setup.TaxYear);
            return (200, new { kind = setup.Kind, accountsAdded = added });
        }

        return (404, new { error = "That is not available in the app yet." });
    }

    private sealed record Passphrase([property: JsonPropertyName("passphrase")] string Value);
    private sealed record BooksSetup(string Kind, int? TaxYear);
}
