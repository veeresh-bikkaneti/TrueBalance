using System.Text;
using Backend.Hosting;
using Backend.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace TrueBalance.Tests.Hosting;

/// <summary>
/// The built screens, served with the launch token injected, no-store and the
/// security headers; anything outside /api and the built files is a 404.
/// </summary>
// These tests set process-wide environment variables (the web root, the connection
// string) while a host builds, so they run one after another, never side by side.
[Collection("ProcessEnvironment")]
public sealed class ShellScreensTests : IDisposable
{
    private const string Token = "test-token-0123456789abcdefghijklmnopqrstuvwxyzABC";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"tb-screens-{Guid.NewGuid():N}");

    public ShellScreensTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Builds a wwwroot with the page and one hashed asset, like the publish step does.</summary>
    private string BuildWwwRoot()
    {
        var webRoot = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(webRoot, "assets"));
        File.WriteAllText(Path.Combine(webRoot, "index.html"),
            "<html><head><title>TrueBalance</title></head><body><div id=\"root\"></div></body></html>");
        File.WriteAllText(Path.Combine(webRoot, "assets", "app-abc123.js"), "console.log('app');");
        return webRoot;
    }

    private async Task<TestServer> StartAsync(string webRoot)
    {
        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseSetting("webroot", webRoot)
                .ConfigureServices(services => services.AddSingleton(new LaunchToken(Token)))
                .Configure(app =>
                {
                    app.UseMiddleware<SecurityHeadersMiddleware>();
                    app.UseShellScreens();
                    app.Run(context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return Task.CompletedTask;
                    });
                }))
            .StartAsync();
        return host.GetTestServer();
    }

    [Fact]
    public async Task The_home_route_returns_the_page_with_the_token_no_store_and_the_csp()
    {
        using var server = await StartAsync(BuildWwwRoot());
        using var client = server.CreateClient();

        var response = await client.GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode);
        Assert.Contains($"<meta name=\"tb-token\" content=\"{Token}\" />", html);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy,
            response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task Every_shell_route_returns_the_same_page()
    {
        using var server = await StartAsync(BuildWwwRoot());
        using var client = server.CreateClient();

        foreach (var route in new[] { "/setup", "/imports", "/intake", "/privacy", "/vault", "/vendors" })
        {
            var response = await client.GetAsync(route);
            Assert.True(response.IsSuccessStatusCode, route);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains("tb-token", html);
        }
    }

    [Fact]
    public async Task A_hashed_asset_is_served_with_the_security_headers()
    {
        using var server = await StartAsync(BuildWwwRoot());
        using var client = server.CreateClient();

        var response = await client.GetAsync("/assets/app-abc123.js");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal("console.log('app');", body);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task A_path_the_shell_does_not_route_to_is_a_404_not_the_page()
    {
        using var server = await StartAsync(BuildWwwRoot());
        using var client = server.CreateClient();

        var response = await client.GetAsync("/not-a-screen");

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("tb-token", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Without_a_built_wwwroot_nothing_is_served()
    {
        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services => services.AddSingleton(new LaunchToken(Token)))
                .Configure(app =>
                {
                    app.UseMiddleware<SecurityHeadersMiddleware>();
                    app.UseShellScreens();
                    app.Run(context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return Task.CompletedTask;
                    });
                }))
            .StartAsync();
        using var server = host.GetTestServer();
        using var client = server.CreateClient();

        var response = await client.GetAsync("/");

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_non_get_request_to_a_shell_route_is_not_served_as_the_page()
    {
        using var server = await StartAsync(BuildWwwRoot());
        using var client = server.CreateClient();

        var response = await client.PostAsync("/vault", new StringContent("", Encoding.UTF8));

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }
}
