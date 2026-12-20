using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Charts;

/// <summary>
/// BG-164 round 4, through the real HTTP host from a completely fresh data folder — no books
/// setup, no vault setup. The first call the setup screen makes (GET /api/books/settings) must
/// answer 200 or a clear 4xx, never a 500. Round 3 proved the retry UI with a mocked failure;
/// this proves the real backend answer from a clean folder.
/// </summary>
public sealed class FreshLaunchRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-fresh-launch", Guid.NewGuid().ToString("N"));

    public FreshLaunchRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Fresh_folder_first_books_settings_call_is_not_a_500()
    {
        await using var host = await TestHost.OpenFreshAsync(_root);

        var response = await host.GetRawAsync("/api/books/settings");
        var body = await TestHost.BodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK
            || (int)response.StatusCode >= 400 && (int)response.StatusCode < 500,
            $"Fresh-launch GET /api/books/settings answered {(int)response.StatusCode}: {body}");
    }

    [Fact]
    public async Task Fresh_folder_vault_status_call_is_not_a_500()
    {
        await using var host = await TestHost.OpenFreshAsync(_root);

        var response = await host.GetRawAsync("/api/vault/status");
        var body = await TestHost.BodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK
            || (int)response.StatusCode >= 400 && (int)response.StatusCode < 500,
            $"Fresh-launch GET /api/vault/status answered {(int)response.StatusCode}: {body}");
    }

    /// <summary>
    /// BG-164 root cause: the Shell fires /vault/status and /books/settings concurrently on
    /// launch. SqliteBooksMigrator set _migrated = true BEFORE db.Database.Migrate() ran, so a
    /// second thread saw "migrated" and queried a database whose tables did not exist yet.
    /// This fires the same concurrent first calls the real window makes.
    /// </summary>
    [Fact]
    public async Task Fresh_folder_concurrent_first_calls_are_not_500()
    {
        await using var host = await TestHost.OpenFreshAsync(_root);

        var routes = new[] { "/api/books/settings", "/api/vault/status", "/api/books/settings" };
        var responses = await Task.WhenAll(routes.Select(r => host.GetRawAsync(r)));

        for (var i = 0; i < routes.Length; i++)
        {
            var body = await TestHost.BodyAsync(responses[i]);
            Assert.True(
                responses[i].StatusCode == HttpStatusCode.OK
                || (int)responses[i].StatusCode >= 400 && (int)responses[i].StatusCode < 500,
                $"Concurrent fresh-launch GET {routes[i]} answered {(int)responses[i].StatusCode}: {body}");
        }
    }
}
