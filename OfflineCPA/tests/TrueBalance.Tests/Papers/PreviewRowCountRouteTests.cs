using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-189 round 3, through the real HTTP host from fresh seeded books: a preview that truncates
/// rows says so. A 13-row CSV requested with rows=12 either shows all 13 rows or carries a
/// rowCountNotice like "Showing 12 of 13" — never 12 of 13 silently.
/// </summary>
public sealed class PreviewRowCountRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-preview-rows", Guid.NewGuid().ToString("N"));

    public PreviewRowCountRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Preview_shows_all_rows_or_says_showing_x_of_y()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var csv = "Date,Description,Amount\n"
            + string.Join("\n", Enumerable.Range(1, 13).Select(i => $"01/{i:00}/2026,Row {i},-1.00"));
        var paper = await host.UploadAsync(csv, "thirteen-rows.csv");

        var preview = await host.GetAsync($"/api/papers/{paper}/preview?rows=12");

        var table = preview.GetProperty("tables").EnumerateArray()
            .OrderByDescending(t => t.GetProperty("rows").GetArrayLength())
            .First();
        var shown = table.GetProperty("rows").GetArrayLength();
        var notice = preview.TryGetProperty("rowCountNotice", out var n) && n.ValueKind != System.Text.Json.JsonValueKind.Null
            ? n.GetString()
            : null;

        Assert.True(
            shown == 13 || (notice is not null && notice.Contains("Showing 12 of 13", StringComparison.OrdinalIgnoreCase)),
            $"Preview showed {shown} of 13 rows with rowCountNotice [{notice ?? "<none>"}].");
    }
}
