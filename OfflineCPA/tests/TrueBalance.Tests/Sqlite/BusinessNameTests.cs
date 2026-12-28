using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Backend.Hosting;
using Backend.Security;
using Infrastructure.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Sqlite;

/// <summary>
/// W1 item 1: setup asks for the business name the approved setup mockup shows, keeps
/// it on the one settings row, and reads it back on the books summary. The name is the
/// owner's own words, so a refusal never repeats it.
/// </summary>
public sealed class BusinessNameTests : SqliteStoreTestBase
{
    private const string Name = "Example Studio";

    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(string root)
    {
        var args = new[]
        {
            "--contentRoot", root,
            "--Uploads:Directory", Path.Combine(root, "data", "user-assets"),
            "--Bookkeeping:InputDirectory", Path.Combine(root, "data", "input"),
            "--Exports:Directory", Path.Combine(root, "data", "exports"),
            "--ConnectionStrings:DefaultConnection=",
        };
        var app = BackendHost.Build(args, HostMode.Server, dataFolder: null);
        await app.StartAsync();
        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
        client.DefaultRequestHeaders.Add(
            LocalRequestGuardMiddleware.TokenHeader, app.Services.GetRequiredService<LaunchToken>().Value);
        return (app, client);
    }

    private static async Task<string?> BusinessNameAsync(HttpClient client)
    {
        var settings = await client.GetFromJsonAsync<JsonElement>("/api/books/settings");
        return settings.TryGetProperty("current", out var current) && current.ValueKind == JsonValueKind.Object
            ? current.GetProperty("businessName").GetString()
            : null;
    }

    [Fact]
    public async Task Setup_keeps_the_business_name_and_the_summary_reads_it_back()
    {
        var (app, client) = await StartAsync(Root);
        await using (app)
        using (client)
        {
            var setup = await client.PostAsJsonAsync("/api/books/setup", new { kind = "sole-proprietor", businessName = Name });
            Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());

            Assert.Equal(Name, await BusinessNameAsync(client));
        }
    }

    [Fact]
    public async Task A_name_left_out_leaves_the_summary_empty()
    {
        var (app, client) = await StartAsync(Root);
        await using (app)
        using (client)
        {
            var setup = await client.PostAsJsonAsync("/api/books/setup", new { kind = "sole-proprietor" });
            Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());

            Assert.Equal(string.Empty, await BusinessNameAsync(client));
        }
    }

    [Fact]
    public async Task A_name_that_is_too_long_is_refused_without_repeating_it_and_writes_nothing()
    {
        var (app, client) = await StartAsync(Root);
        await using (app)
        using (client)
        {
            var tooLong = new string('x', BookEndpointsLimit + 1);
            var setup = await client.PostAsJsonAsync("/api/books/setup", new { kind = "sole-proprietor", businessName = tooLong });

            Assert.Equal(HttpStatusCode.BadRequest, setup.StatusCode);
            var body = await setup.Content.ReadFromJsonAsync<JsonElement>();
            var error = body.GetProperty("error").GetString() ?? string.Empty;
            Assert.Equal($"Keep the business name to {BookEndpointsLimit} characters or fewer.", error);
            Assert.DoesNotContain("xxx", error, StringComparison.Ordinal);
            // Nothing was written, so the books are still unset up.
            Assert.Null(await BusinessNameAsync(client));
        }
    }

    private const int BookEndpointsLimit = Backend.Endpoints.BookEndpoints.MaxBusinessNameLength;
}
