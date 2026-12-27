using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Imports;

/// <summary>BG-267, through the real HTTP host: a batch that skipped the Paper inbox still shows its file's name.</summary>
public sealed class BatchFileNameRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-w10", Guid.NewGuid().ToString("N"));

    public BatchFileNameRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_saved_trip_log_template_is_on_the_templates_list()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var paper = await host.UploadAsync("Date,Destination,Purpose,Miles\n2026-03-04,Sample supplier,Sample errand,12.5\n", "trip.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "trip-log" });
        await host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null, name = "Trip sheet",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 }, ["destination"] = new { column = 1 }, ["purpose"] = new { column = 2 }, ["miles"] = new { column = 3 },
            },
            options = (object?)null,
        });
        Assert.Contains((await host.GetAsync("/api/templates")).EnumerateArray(), t => t.GetProperty("name").GetString() == "Trip sheet");
    }

    [Fact]
    public async Task A_batch_outside_the_inbox_shows_its_file_name()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await host.QueueCsvAsync("Date,Description,Amount\n2026-04-03,Sale Y,120.00\n");
        Assert.Equal("statement.csv", Assert.Single((await host.GetAsync("/api/imports")).EnumerateArray()).GetProperty("sourceName").GetString());
    }
}
