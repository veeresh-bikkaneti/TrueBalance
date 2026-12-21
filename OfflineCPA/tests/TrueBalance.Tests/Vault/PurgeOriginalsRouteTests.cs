using System.Net;
using Application.Uploads;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Vault;

/// <summary>
/// BG-010 through the real host: a purge names its year, and with no locked year it refuses in a
/// sentence instead of deleting everything the vault holds. The screen half of this ticket is in
/// wave 2, so the shape here is the API's own.
/// </summary>
public sealed class PurgeOriginalsRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-purge",
        Guid.NewGuid().ToString("N"));

    public PurgeOriginalsRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_purge_with_no_locked_year_is_refused_in_a_sentence()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var refused = await host.PostResponseAsync("/api/vault/purge-originals", new { confirm = true });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains(PurgeOriginals.NoLockedYear, await TestHost.BodyAsync(refused));
    }
}
