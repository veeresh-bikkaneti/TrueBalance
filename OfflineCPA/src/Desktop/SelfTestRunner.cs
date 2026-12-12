using System.Net;
using System.Text.RegularExpressions;
using Backend.Security;

namespace TrueBalance.Desktop;

/// <summary>
/// TrueBalance.exe --self-test: starts the local server with no window and a temporary
/// data folder, checks the front door (the token meta and the security headers), calls
/// the vault status with the token and without it, cleans up, and exits 0 or 1.
/// </summary>
internal static partial class SelfTestRunner
{
    [GeneratedRegex("""<meta name="tb-token" content="(?<token>[^"]+)""")]
    private static partial Regex TokenMeta();

    public static async Task<int> RunAsync()
    {
        var tempFolder = AppFolders.SelfTestFolder(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        AppHost? host = null;
        try
        {
            Directory.CreateDirectory(tempFolder);
            host = await AppHost.StartAsync(Array.Empty<string>(), tempFolder);

            // The only HttpClient in the desktop app. It calls 127.0.0.1 for
            // --self-test and nowhere else. Every other call stays off the network.
            using var http = new HttpClient
            {
                BaseAddress = new Uri($"http://127.0.0.1:{host.Port}/"),
                Timeout = TimeSpan.FromSeconds(30),
            };

            using var page = await http.GetAsync("/");
            page.EnsureSuccessStatusCode();

            foreach (var header in new[] { "Content-Security-Policy", "X-Content-Type-Options", "Referrer-Policy" })
            {
                if (!page.Headers.Contains(header))
                {
                    throw new InvalidOperationException($"The page is missing the {header} header.");
                }
            }

            var html = await page.Content.ReadAsStringAsync();
            var token = TokenMeta().Match(html).Groups["token"].Value;
            if (token.Length == 0)
            {
                throw new InvalidOperationException("The page does not carry the launch token.");
            }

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

            Console.WriteLine("Self-test passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Self-test failed: {ex.Message}");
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
