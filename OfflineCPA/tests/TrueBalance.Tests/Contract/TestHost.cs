using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Application.Interfaces;
using Backend.Hosting;
using Backend.Security;
using Infrastructure.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace TrueBalance.Tests.Contract;

/// <summary>
/// The full backend on a throwaway encrypted database for the wire contract tests: no fakes,
/// no shortcuts past the wire. Same shape as the host the paper route tests use.
/// </summary>
internal sealed class TestHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly HttpClient _client;

    private TestHost(WebApplication app, HttpClient client)
    {
        _app = app;
        _client = client;
    }

    public static async Task<TestHost> OpenAsync(string root)
    {
        var host = await OpenFreshAsync(root);
        await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor" });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    /// <summary>
    /// BG-164: a host on a completely fresh data folder — no books setup, no vault setup.
    /// The first call the setup screen makes must not 500.
    /// </summary>
    /// <param name="clock">When set, replaces the system clock, so a test can pin "today" and the time zone.</param>
    public static async Task<TestHost> OpenFreshAsync(string root, IClock? clock = null)
    {
        var args = new[]
        {
            "--contentRoot", root,
            "--Uploads:Directory", Path.Combine(root, "data", "user-assets"),
            "--Bookkeeping:InputDirectory", Path.Combine(root, "data", "input"),
            "--Exports:Directory", Path.Combine(root, "data", "exports"),
            "--ConnectionStrings:DefaultConnection=",
        };
        var app = BackendHost.Build(args, HostMode.Server, dataFolder: null,
            clock is null ? null : services => services.AddSingleton(clock));
        await app.StartAsync();
        var port = app.Services.GetRequiredService<LocalServerOptions>().Port;
        var token = app.Services.GetRequiredService<LaunchToken>();
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
        client.DefaultRequestHeaders.Add(LocalRequestGuardMiddleware.TokenHeader, token.Value);
        return new TestHost(app, client);
    }

    public async Task<JsonElement> GetAsync(string route) => await Read(await _client.GetAsync(route), route);

    /// <summary>Raw GET that returns the response without asserting success — for fresh-launch probes.</summary>
    public async Task<HttpResponseMessage> GetRawAsync(string route) => await _client.GetAsync(route);

    /// <summary>Raw GET for routes that answer a file download or an error instead of success JSON.</summary>
    public async Task<HttpResponseMessage> GetResponseAsync(string route) => await _client.GetAsync(route);

    public async Task<JsonElement> PostAsync(string route, object? body = null)
        => await Read(await _client.PostAsJsonAsync(route, body ?? new { }), route);

    /// <summary>Raw POST for routes expected to refuse: answers the response without asserting success.</summary>
    public async Task<HttpResponseMessage> PostResponseAsync(string route, object? body = null)
        => await _client.PostAsJsonAsync(route, body ?? new { });

    public async Task<JsonElement> PatchAsync(string route, object body)
        => await Read(await _client.PatchAsJsonAsync(route, body), route);

    public async Task<JsonElement> PutAsync(string route, object? body = null)
        => await Read(await _client.PutAsJsonAsync(route, body ?? new { }), route);

    /// <summary>Raw PUT for routes expected to refuse: answers the response without asserting success.</summary>
    public async Task<HttpResponseMessage> PutResponseAsync(string route, object? body = null)
        => await _client.PutAsJsonAsync(route, body ?? new { });

    /// <summary>One file through the import screen's upload route.</summary>
    public async Task<JsonElement> ImportUploadAsync(byte[] bytes, string fileName, string contentType)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(file, "file", fileName);
        return await Read(await _client.PostAsync("/api/upload", content), "/api/upload");
    }

    /// <summary>A statement through the import screen's own upload; answers the batch it queued.</summary>
    public async Task<Guid> QueueCsvAsync(string csv)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "statement.csv");
        return (await Read(await _client.PostAsync("/api/upload", content), "/api/upload")).GetProperty("importBatchId").GetGuid();
    }

    /// <summary>Raw DELETE for routes expected to refuse or to delete: no success assert.</summary>
    public async Task<HttpResponseMessage> DeleteResponseAsync(string route)
        => await _client.DeleteAsync(route);

    /// <summary>The response body as text, for error-message assertions on refusals.</summary>
    public static async Task<string> BodyAsync(HttpResponseMessage response)
        => await response.Content.ReadAsStringAsync();

    /// <summary>Raw POST that returns the response without asserting success — for refusal tests.</summary>
    public async Task<HttpResponseMessage> PostRawAsync(string route, object? body = null)
        => await _client.PostAsJsonAsync(route, body ?? new { });

    public async Task<Guid> FirstAccountAsync(string type)
        => (await GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("type").GetString() == type).GetProperty("accountId").GetGuid();

    public Task<Guid> UploadAsync(string csv, string fileName) => UploadAsync(Encoding.UTF8.GetBytes(csv), fileName);

    public async Task<Guid> UploadAsync(byte[] bytes, string fileName)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "files", fileName);
        var ids = (await Read(await _client.PostAsync("/api/papers", content), "/api/papers")).GetProperty("ids");
        return ids.EnumerateArray().Single().GetGuid();
    }

    /// <summary>A statement paper taken through kind and layout only, stopped at the check screen.</summary>
    public async Task SaveStatementTemplateAsync(Guid paper)
    {
        await PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        var preview = await GetAsync($"/api/papers/{paper}/preview?rows=50");
        var table = preview.GetProperty("tables").EnumerateArray()
            .OrderByDescending(t => t.GetProperty("rows").GetArrayLength())
            .Select(t => t.GetProperty("headers").EnumerateArray().Select(h => (h.GetString() ?? "").ToLowerInvariant()).ToList())
            .First();
        var fieldMap = new Dictionary<string, object?>();
        foreach (var (field, words) in new[]
                 {
                     ("date", new[] { "date" }),
                     ("description", new[] { "description", "details" }),
                     ("amount", new[] { "amount" }),
                 })
        {
            var column = table.FindIndex(header => words.Any(word => header.Contains(word)));
            Assert.True(column >= 0, $"no {field} column among [{string.Join(", ", table)}]");
            fieldMap[field] = new { column };
        }
        await PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Fake layout",
            fieldMap,
            options = (object?)null,
        });
    }

    /// <summary>A statement paper taken all the way to a staged batch, and the batch id back.</summary>
    public async Task<Guid> AddStatementAsync(Guid paper, Guid bank)
    {
        await SaveStatementTemplateAsync(paper);
        var added = await PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
        Assert.Equal("import", added.GetProperty("destination").GetString());
        return added.GetProperty("batchId").GetGuid();
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response, string route)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{route} answered {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    /// <summary>
    /// Direct service access for seeding a state no route can produce — the stranded paper
    /// states the BG-219 recovery has to handle (marked added, rows nowhere, flags set).
    /// </summary>
    public async Task<T> WithServicesAsync<T>(Func<IServiceProvider, Task<T>> seed)
    {
        using var scope = _app.Services.CreateScope();
        return await seed(scope.ServiceProvider);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }
}
