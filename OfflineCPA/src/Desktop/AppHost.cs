using Application.Interfaces;
using Backend.Hosting;
using Backend.Security;
using Domain.Entities;
using Infrastructure.Data;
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

    private AppHost(WebApplication app, int port)
    {
        _app = app;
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
    public Task<bool> BooksAreLockedAsync()
    {
        try
        {
            var vault = _app.Services.GetService<IVaultControl>();
            return Task.FromResult(vault is { Created: true, Unlocked: false });
        }
        catch (Exception)
        {
            return Task.FromResult(false);
        }
    }

    /// <summary>
    /// For --self-test only: adds a calendar-year period, because no route creates one yet
    /// (backlog TD-013). Needs the books unlocked.
    /// </summary>
    public async Task AddPeriodAsync(int year)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OfflineCPADbContext>();
        db.Periods.Add(Period.Create($"Self-test {year}", new DateOnly(year, 1, 1), new DateOnly(year, 12, 31)));
        await db.SaveChangesAsync();
    }

    public static async Task<AppHost> StartAsync(
        string[] args,
        string? dataFolder,
        CancellationToken cancellationToken = default)
    {
        var folder = dataFolder ?? throw new ArgumentNullException(nameof(dataFolder));
        var screens = EmbeddedScreens.Materialize(typeof(AppHost).Assembly, Path.Combine(folder, "screens"));
        // The seed charts and tax maps are inside the exe too; the services read them from here.
        Infrastructure.Services.ContentFolder.Root =
            EmbeddedScreens.MaterializeContent(typeof(AppHost).Assembly, Path.Combine(folder, "content"));
        var notes = new List<string>();
        WebApplication app;
        using (var scope = DesktopLaunch.Open(args, screens, notes))
        {
            foreach (var note in notes)
            {
                AppLog.Info(note);
            }

            app = BackendHost.Build(scope.Args, HostMode.Desktop, folder);
        }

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
