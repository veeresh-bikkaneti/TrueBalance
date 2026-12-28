using System.Net;
using System.Net.Http.Json;
using System.Text;
using Backend.Hosting;
using Backend.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Desktop;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Desktop;

/// <summary>
/// What --self-test proves: the screens come from inside the exe, and the setup,
/// unlock, import, post and export flow works over HTTP on fake data.
/// </summary>
// These tests set process-wide environment variables (the web root, the connection
// string) while a host builds, so they run one after another, never side by side.
[Collection("ProcessEnvironment")]
public sealed class SelfTestChecksTests : SqliteStoreTestBase
{
    private const string Index =
        "<html><head><meta name=\"tb-token\" content=\"fake-token\">" +
        "<script type=\"module\" src=\"/assets/index-abc.js\"></script></head>" +
        "<body><div id=\"root\"></div></body></html>";

    private static HttpClient Client(Func<string, HttpResponseMessage> answer)
        => new(new FakeHandler(answer)) { BaseAddress = new Uri("http://127.0.0.1:1/") };

    private static HttpResponseMessage Page(string html)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(html, Encoding.UTF8, "text/html"),
        };
        response.Headers.Add("Content-Security-Policy", "default-src 'self'");
        response.Headers.Add("X-Content-Type-Options", "nosniff");
        response.Headers.Add("Referrer-Policy", "no-referrer");
        return response;
    }

    private static HttpResponseMessage Asset(string body, string type)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, type) };

    [Fact]
    public async Task Screens_check_returns_the_token_when_the_page_and_an_asset_load()
    {
        using var http = Client(path => path == "/" ? Page(Index) : Asset("var x=1;", "text/javascript"));
        Assert.Equal("fake-token", await SelfTestChecks.CheckScreensAsync(http));
    }

    [Theory]
    [InlineData("missing-root")]
    [InlineData("no-asset")]
    [InlineData("asset-404")]
    [InlineData("asset-wrong-type")]
    [InlineData("asset-empty")]
    [InlineData("home-404")]
    public async Task Screens_check_fails_with_a_clear_message_when_screens_are_missing(string problem)
    {
        using var http = Client(path =>
        {
            if (path == "/")
            {
                return problem switch
                {
                    "home-404" => new HttpResponseMessage(HttpStatusCode.NotFound),
                    "missing-root" => Page(Index.Replace("id=\"root\"", "id=\"other\"")),
                    "no-asset" => Page(Index.Replace("/assets/index-abc.js", "/elsewhere.js")),
                    _ => Page(Index),
                };
            }

            return problem switch
            {
                "asset-404" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "asset-wrong-type" => Asset("<html></html>", "text/html"),
                _ => Asset(string.Empty, "text/javascript"),
            };
        });

        var error = await Assert.ThrowsAsync<SelfTestFailure>(() => SelfTestChecks.CheckScreensAsync(http));
        Assert.True(error.Message.Length > 20);
    }

    [WindowsFact]
    public async Task The_desktop_host_serves_screens_and_an_asset_the_self_test_accepts()
    {
        var screens = Path.Combine(Root, "screens");
        Directory.CreateDirectory(Path.Combine(screens, "assets"));
        File.WriteAllText(Path.Combine(screens, "index.html"), Index);
        File.WriteAllText(Path.Combine(screens, "assets", "index-abc.js"), "var x=1;");
        var notes = new List<string>();
        WebApplication app;
        using (var scope = DesktopLaunch.Open(Array.Empty<string>(), screens, notes, Root))
        {
            app = BackendHost.Build(scope.Args, HostMode.Desktop, Path.Combine(Root, "data"));
        }

        await app.StartAsync();
        try
        {
            var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            var token = await SelfTestChecks.CheckScreensAsync(http);
            Assert.Equal(app.Services.GetRequiredService<LaunchToken>().Value, token);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_setup_to_export_flow_works_over_http_on_fake_data()
    {
        var args = new[]
        {
            "--contentRoot", Root,
            "--Uploads:Directory", Path.Combine(Root, "data", "user-assets"),
            "--Bookkeeping:InputDirectory", Path.Combine(Root, "data", "input"),
            "--Exports:Directory", Path.Combine(Root, "data", "exports"),
            "--ConnectionStrings:DefaultConnection=",
        };
        using var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
        await app.StartAsync();
        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        var token = app.Services.GetRequiredService<LaunchToken>().Value;
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };

        var steps = new List<string>();
        await SelfTestChecks.RunFlowAsync(http, token, async () =>
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Infrastructure.Data.OfflineCPADbContext>();
            db.Periods.Add(Domain.Entities.Period.Create("Fake year", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
            await db.SaveChangesAsync();
        }, steps.Add, Path.Combine(Root, "data"));

        Assert.Equal(new[] { "setup ok", "unlock ok", "import ok", "post ok", "export ok" }, steps);
    }

    [Fact]
    public async Task A_failed_flow_step_names_the_step_and_status_but_no_body_or_secret()
    {
        using var http = Client(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = JsonContent.Create(new { error = "secret-detail C:\\private\\path" }),
        });

        var error = await Assert.ThrowsAsync<SelfTestFailure>(
            () => SelfTestChecks.RunFlowAsync(http, "t", () => Task.CompletedTask, _ => { }, Root));

        Assert.Equal("The setup step returned 400.", error.Message);
    }

    private sealed class FakeHandler(Func<string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(answer(request.RequestUri!.AbsolutePath));
    }
}
