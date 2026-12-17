using System.Net;
using Backend.Security;

namespace TrueBalance.Desktop;

/// <summary>
/// TrueBalance.exe --self-test: starts the local server with no window and a temporary
/// data folder, checks that the screens come from inside the exe, calls the vault status
/// with the token and without it, runs the setup-to-export flow on fake data, cleans up,
/// and exits 0 or 1. The checks themselves are in SelfTestChecks.
/// </summary>
internal static class SelfTestRunner
{
    public static async Task<int> RunAsync()
    {
        var tempFolder = AppFolders.SelfTestFolder(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        AppHost? host = null;
        try
        {
            Directory.CreateDirectory(tempFolder);
            try
            {
                host = await AppHost.StartAsync(Array.Empty<string>(), tempFolder);
            }
            catch (InvalidOperationException ex) when (ex.Message.StartsWith("The app's ", StringComparison.Ordinal))
            {
                // Our own sentence for missing screens or files, with no path in it.
                throw new SelfTestFailure(ex.Message);
            }

            // The only HttpClient in the desktop app. It calls 127.0.0.1 for
            // --self-test and nowhere else. Every other call stays off the network.
            using var http = new HttpClient
            {
                BaseAddress = new Uri($"http://127.0.0.1:{host.Port}/"),
                Timeout = TimeSpan.FromSeconds(30),
            };

            var token = await SelfTestChecks.CheckScreensAsync(http);

            using var withToken = await http.SendAsync(Get("/api/vault/status", token));
            if (withToken.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException($"The vault status with the token returned {withToken.StatusCode}.");
            }

            using var withoutToken = await http.SendAsync(Get("/api/vault/status", null));
            if (withoutToken.StatusCode != HttpStatusCode.Unauthorized)
            {
                throw new InvalidOperationException($"The vault status without the token returned {withoutToken.StatusCode}.");
            }

            await SelfTestChecks.RunFlowAsync(http, token, () => host.AddPeriodAsync(2026), Console.WriteLine);

            Console.WriteLine("Self-test passed.");
            return 0;
        }
        catch (SelfTestFailure ex)
        {
            Console.Error.WriteLine($"Self-test failed: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            // Other exceptions can carry a path or an address, so only the type is printed.
            Console.Error.WriteLine($"Self-test failed: unexpected {ex.GetType().Name}.");
            return 1;
        }
        finally
        {
            if (host is not null)
            {
                await host.StopAsync();
                await host.DisposeAsync();
            }

            DeleteFolder(tempFolder);
        }
    }

    private static HttpRequestMessage Get(string path, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, token);
        }

        return request;
    }

    private static void DeleteFolder(string folder)
    {
        // The server may let go of a file a moment after it stops, so try a few times.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return;
            }
            catch (IOException)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }
}
