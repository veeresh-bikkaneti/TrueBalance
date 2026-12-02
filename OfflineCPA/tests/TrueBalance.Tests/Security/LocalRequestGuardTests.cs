using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using Backend.Security;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace TrueBalance.Tests.Security;

public class LocalRequestGuardTests
{
    private const int Port = 5080;
    private const string Token = "test-token-0123456789abcdefghijklmnopqrstuvwxyzABC";
    private const string DevOrigin = "http://localhost:5173";

    private static async Task<IHost> StartAsync(string environment = "Production", string? devOrigin = null)
    {
        var options = new LocalServerOptions { Port = Port, DevServerOrigin = devOrigin };
        return await new HostBuilder()
            .UseEnvironment(environment)
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddSingleton(options);
                    services.AddSingleton(new LaunchToken(Token));
                })
                .Configure(app =>
                {
                    app.UseMiddleware<SecurityHeadersMiddleware>();
                    app.UseMiddleware<LocalRequestGuardMiddleware>();
                    app.Run(context =>
                    {
                        context.Response.StatusCode = 200;
                        return context.Response.WriteAsync("ok");
                    });
                }))
            .StartAsync();
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string? token = null, string? origin = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Add(LocalRequestGuardMiddleware.TokenHeader, token);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return request;
    }

    [Fact]
    public async Task A_foreign_host_gets_421_and_reaches_no_endpoint()
    {
        using var host = await StartAsync();
        using var client = host.GetTestClient();
        var request = Request(HttpMethod.Get, "/api/ping", Token);
        request.Headers.Host = "evil.example";

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.MisdirectedRequest, response.StatusCode);
        Assert.DoesNotContain("ok", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-token")]
    public async Task An_api_call_without_the_right_token_gets_401(string? token)
    {
        using var host = await StartAsync();
        using var client = host.GetTestClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{Port}");

        var response = await client.SendAsync(Request(HttpMethod.Get, "/api/ping", token));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_api_call_with_the_right_token_works()
    {
        using var host = await StartAsync();
        using var client = host.GetTestClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{Port}");

        var response = await client.SendAsync(Request(HttpMethod.Get, "/api/ping", Token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_write_from_another_origin_gets_403_and_no_response_has_a_cors_header()
    {
        using var host = await StartAsync();
        using var client = host.GetTestClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{Port}");

        var refused = await client.SendAsync(Request(HttpMethod.Post, "/api/books/setup", Token, "https://evil.example"));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var ownOrigin = await client.SendAsync(Request(HttpMethod.Post, "/api/books/setup", Token, $"http://127.0.0.1:{Port}"));
        Assert.Equal(HttpStatusCode.OK, ownOrigin.StatusCode);

        foreach (var response in new[] { refused, ownOrigin })
        {
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }
    }

    [Fact]
    public async Task Every_response_has_the_security_headers_and_api_responses_are_no_store()
    {
        using var host = await StartAsync();
        using var client = host.GetTestClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{Port}");

        var page = await client.SendAsync(Request(HttpMethod.Get, "/"));
        var api = await client.SendAsync(Request(HttpMethod.Get, "/api/ping", Token));

        foreach (var response in new[] { page, api })
        {
            Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, response.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        }

        Assert.Contains("no-store", api.Headers.CacheControl?.ToString() ?? string.Empty);
        Assert.DoesNotContain("no-store", page.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task The_dev_server_origin_is_off_by_default_and_on_only_in_development()
    {
        using var production = await StartAsync("Production", DevOrigin);
        using var productionClient = production.GetTestClient();
        var refused = Request(HttpMethod.Get, "/");
        refused.Headers.Host = "localhost:5173";
        Assert.Equal(HttpStatusCode.MisdirectedRequest, (await productionClient.SendAsync(refused)).StatusCode);

        using var development = await StartAsync("Development", DevOrigin);
        using var developmentClient = development.GetTestClient();
        var allowed = Request(HttpMethod.Get, "/");
        allowed.Headers.Host = "localhost:5173";
        Assert.Equal(HttpStatusCode.OK, (await developmentClient.SendAsync(allowed)).StatusCode);
    }

    [Fact]
    public void The_launch_token_is_256_bits_of_url_safe_text_and_matches_only_itself()
    {
        var token = LaunchToken.Generate();

        Assert.Equal(43, token.Value.Length);
        Assert.DoesNotContain('+', token.Value);
        Assert.DoesNotContain('/', token.Value);
        Assert.True(token.Matches(token.Value));
        Assert.False(token.Matches(token.Value + "x"));
        Assert.False(token.Matches(null));
        Assert.NotEqual(token.Value, LaunchToken.Generate().Value);
    }

    [Fact]
    public void The_launch_token_is_written_into_the_page_head()
    {
        var page = LaunchPage.InjectToken("<!doctype html><html><head><title>TrueBalance</title></head><body></body></html>", "abc_DEF-123");

        Assert.Contains("<head><meta name=\"tb-token\" content=\"abc_DEF-123\" /><title>", page);
    }
}
