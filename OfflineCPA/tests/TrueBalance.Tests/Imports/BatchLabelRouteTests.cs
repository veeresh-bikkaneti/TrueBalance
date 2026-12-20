using System.Net;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Imports;

/// <summary>
/// BG-192 round 4, through the real HTTP host from fresh seeded books: two statement papers
/// added on the same day produce two batches whose labels read apart. Each batch carries its
/// source paper's file name (sourceName), so the Sort screen never shows two identical rows.
/// </summary>
public sealed class BatchLabelRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-batch-label", Guid.NewGuid().ToString("N"));

    public BatchLabelRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Two_batches_carry_their_own_source_file_names()
    {
        await using var host = await TestHost.OpenAsync(_root);

        var accounts = await host.GetAsync("/api/ledger/accounts");
        var bank = accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == "1000")
            .GetProperty("accountId").GetGuid();

        var csvA = "Date,Description,Amount\n01/05/2026,Coffee,-4.50\n";
        var csvB = "Date,Description,Amount\n01/06/2026,Lunch,-12.00\n";
        var paperA = await host.UploadAsync(csvA, "january-checking.csv");
        var paperB = await host.UploadAsync(csvB, "january-savings.csv");
        await host.AddStatementAsync(paperA, bank);
        await host.AddStatementAsync(paperB, bank);

        var batches = await host.GetAsync("/api/imports");
        var names = batches.EnumerateArray()
            .Select(b => b.TryGetProperty("sourceName", out var n) && n.ValueKind != System.Text.Json.JsonValueKind.Null
                ? n.GetString()
                : null)
            .ToList();

        Assert.Equal(2, names.Count);
        Assert.Contains("january-checking.csv", names);
        Assert.Contains("january-savings.csv", names);
        Assert.NotEqual(names[0], names[1]);
    }
}
