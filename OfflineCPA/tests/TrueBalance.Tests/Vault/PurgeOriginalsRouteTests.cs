using System.Net;
using System.Text.Json;
using Application.Papers;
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

    [Fact]
    public async Task After_a_successful_purge_the_preview_no_longer_offers_the_purged_file()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var year = DateTime.Now.Year;
        await host.UploadAsync($"date,description,amount\n{year}-01-05,Fake row,10.00\n", "fake-jan.csv");

        // Lock this year; the uploaded paper is unimported, so the owner leaves it out on purpose.
        var close = await host.PostResponseAsync($"/api/ledger/years/{year}/close", new { allowUnimportedPapers = true });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        // The preview offers the one stored original.
        var before = await PreviewAsync(host, year);
        Assert.Equal(1, before.GetProperty("count").GetInt32());

        // The purge deletes the file.
        var purged = await host.PostResponseAsync("/api/vault/purge-originals", new { year, confirm = true });
        Assert.Equal(HttpStatusCode.OK, purged.StatusCode);
        using var purgedDoc = JsonDocument.Parse(await TestHost.BodyAsync(purged));
        Assert.Equal(1, purgedDoc.RootElement.GetProperty("deleted").GetInt32());

        // BG-242: the preview is built from vault file existence, not from the paper record,
        // which the purge leaves behind — so it now agrees with what is actually on disk.
        var after = await PreviewAsync(host, year);
        Assert.Equal(0, after.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task The_preview_still_lists_the_waiting_line_protection_for_a_file_that_exists()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var year = DateTime.Now.Year;
        var paper = await host.UploadAsync($"date,description,amount\n{year}-01-05,Fake row,10.00\n", "fake-jan.csv");
        var bank = await host.FirstAccountAsync("asset");
        await host.AddStatementAsync(paper, bank); // rows staged and still waiting in Sort and post

        var close = await host.PostResponseAsync($"/api/ledger/years/{year}/close", new { allowUnimportedPapers = true });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var preview = await PreviewAsync(host, year);
        Assert.Equal(0, preview.GetProperty("count").GetInt32());
        var refused = preview.GetProperty("refused").EnumerateArray().ToList();
        Assert.Single(refused);
        Assert.Contains("still waiting in Sort and post", refused[0].GetProperty("reason").GetString());
    }

    // A fixed zone, because CI runs in UTC where a local-year bug cannot show.
    [Fact]
    public void A_Dec_31_evening_upload_belongs_to_the_year_on_the_uploaders_clock()
    {
        var central = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(-6), "t", "t");

        var local = PaperAddChecks.LocalTime(new DateTime(2027, 1, 1, 0, 30, 0), central);

        Assert.Equal(new DateTime(2026, 12, 31, 18, 30, 0), local);
    }

    /// <summary>The route answers a preview with the result body and a 400 status (nothing was purged).</summary>
    private static async Task<JsonElement> PreviewAsync(TestHost host, int year)
    {
        var response = await host.PostResponseAsync("/api/vault/purge-originals", new { year, confirm = false });
        return JsonDocument.Parse(await TestHost.BodyAsync(response)).RootElement.Clone();
    }
}
