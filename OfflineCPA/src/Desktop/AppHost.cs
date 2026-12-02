using Backend.Hosting;
using Backend.Security;
using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Desktop;

/// <summary>
/// The in-process local server: starts it, reads the real port back, and stops it
/// within a bound. Nothing else in the desktop app talks to the server directly.
/// </summary>
public sealed class AppHost : IAsyncDisposable
{
    /// <summary>Closing the window waits for the server this long, no more.</summary>
    public static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    private readonly WebApplication _app;
    private readonly LaunchToken _token;

    private AppHost(WebApplication app, int port)
    {
        _app = app;
        _token = app.Services.GetRequiredService<LaunchToken>();
        Port = port;
    }

    /// <summary>The port the system picked for 127.0.0.1:0.</summary>
    public int Port { get; }

    /// <summary>
    /// Whether the books need unlocking: a vault exists and is locked. The
    /// window then opens on step 2's route instead of home. Any failure to
    /// answer counts as "start on home"; the screen itself shows the real
    /// state once loaded.
    /// </summary>
    public async Task<bool> BooksAreLockedAsync()
    {
        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{Port}/api/vault/status");
            request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, _token.Value);
            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var status = await response.Content.ReadFromJsonAsync<VaultStatus>();
            return status is { Created: true, Unlocked: false };
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed record VaultStatus(bool Created, bool Unlocked);

    public static async Task<AppHost> StartAsync(
        string[] args,
        string? dataFolder,
        CancellationToken cancellationToken = default)
    {
        var app = BackendHost.Build(args, HostMode.Desktop, dataFolder);
        await app.StartAsync(cancellationToken);

        // The host listens on 127.0.0.1 port 0; the real port is written back to the
        // server options once it has started. If that has not happened yet, read the
        // server's own address list, the same way the server's Program.cs does.
        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        if (port <= 0)
        {
            var address = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
            if (address is not null)
            {
                port = new Uri(address).Port;
            }
        }

        if (port <= 0)
        {
            throw new InvalidOperationException("The local server did not report the port it is listening on.");
        }

        return new AppHost(app, port);
    }

    /// <summary>Stops the local server and waits for it, up to ten seconds.</summary>
    public async Task StopAsync()
    {
        using var cts = new CancellationTokenSource(StopTimeout);
        try
        {
            await _app.StopAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // The ten seconds ran out; the window is already closing, so the app ends here.
        }
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
