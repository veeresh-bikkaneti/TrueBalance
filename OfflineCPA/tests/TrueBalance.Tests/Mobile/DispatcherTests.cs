using System.Text.Json;
using Mobile.Bridge;

namespace TrueBalance.Tests.Mobile;

/// <summary>The phone has no server, so these drive its in-process route table with the page's own request bodies.</summary>
public sealed class DispatcherTests : IDisposable
{
    private const string Pass = "synthetic spike passphrase 1";
    private readonly string _root = Directory.CreateTempSubdirectory("tb-bridge-").FullName;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static async Task<(int Status, JsonElement Body)> Call(Dispatcher bridge, string method, string path, object? body = null)
    {
        var request = new BridgeRequest("1", method, path, body is null ? null : JsonSerializer.Serialize(body));
        var reply = JsonSerializer.Deserialize<BridgeResponse>(
            await bridge.HandleAsync(JsonSerializer.Serialize(request)), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        return (reply.Status, JsonDocument.Parse(reply.Body).RootElement);
    }

    [Theory]
    [InlineData("business", 2026, "Unknown books kind")]
    [InlineData("sole-proprietor", 1999, "no tax-form map")]
    public async Task A_refused_books_setup_is_a_400_with_a_plain_sentence(string kind, int taxYear, string expected)
    {
        var bridge = new Dispatcher(_root);
        await Call(bridge, "POST", "/vault/setup", new { passphrase = Pass });

        var (status, body) = await Call(bridge, "POST", "/books/setup", new { kind, taxYear });

        Assert.Equal(400, status);
        var error = body.GetProperty("error").GetString()!;
        Assert.Contains(expected, error);
        Assert.DoesNotContain("Parameter", error);
    }

    [Fact]
    public async Task A_posted_entry_is_still_balanced_after_a_restart_and_unlock()
    {
        var first = new Dispatcher(_root);
        await Call(first, "POST", "/vault/setup", new { passphrase = Pass });
        Assert.Equal(200, (await Call(first, "POST", "/books/setup", new { kind = "sole-proprietor", taxYear = 2026 })).Status);
        var posted = await Call(first, "POST", "/spike/entry", new { date = "2026-03-02", amount = 125.50m });
        Assert.Equal(200, posted.Status);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var second = new Dispatcher(_root);
        Assert.Equal(400, (await Call(second, "GET", "/spike/trial-balance")).Status);
        Assert.Equal(400, (await Call(second, "POST", "/vault/unlock", new { passphrase = "wrong passphrase here" })).Status);
        Assert.Equal(200, (await Call(second, "POST", "/vault/unlock", new { passphrase = Pass })).Status);
        var (status, body) = await Call(second, "GET", "/spike/trial-balance");

        Assert.Equal(200, status);
        Assert.Equal(125.50m, body.GetProperty("debits").GetDecimal());
        Assert.Equal(125.50m, body.GetProperty("credits").GetDecimal());
        Assert.Equal(0m, body.GetProperty("difference").GetDecimal());
    }
}
