using System.Globalization;
using System.IO.Compression;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>TD-042, through the real HTTP host: with an inventory account, lines 35 and 41 come from the books.</summary>
public sealed class InventoryCostOfGoodsRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-inventory", Guid.NewGuid().ToString("N"));

    public InventoryCostOfGoodsRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Theory]
    [InlineData(false)] // purchases to 5000, then a year-end count entry
    [InlineData(true)] // purchases to 1200, then a year-end count entry
    public async Task Either_way_of_booking_purchases_gives_the_same_lines_and_nothing_counts_twice(bool buyIntoStock)
    {
        await using var host = await TestHost.OpenAsync(_root);
        await host.PostAsync("/api/ledger/opening-balances", new
        {
            lines = new[]
            {
                new { accountId = await IdAsync(host, "1200"), amount = 4000m },
                new { accountId = await IdAsync(host, "3000"), amount = -4000m },
            },
        });
        await PostAsync(host, "1200", "3000", 500m, "2026-01-02"); // a late starting balance, dated in the year
        await PostAsync(host, "1000", "4000", 30000m);
        await PostAsync(host, buyIntoStock ? "1200" : "5000", "1000", 9500m);
        if (buyIntoStock) await PostAsync(host, "5000", "1200", 11000m, "2026-12-31");
        else await PostAsync(host, "5000", "1200", 1500m, "2026-12-31");
        // Typed opening and closing are ignored once the account is in use; typed labor still adds.
        await host.PutAsync("/api/reports/cost-of-goods?year=2026", new { openingInventory = 999m, closingInventory = 111m, labor = 200m });

        var info = await host.GetAsync("/api/reports/cost-of-goods?year=2026");
        decimal Line(string name) => info.GetProperty(name).GetDecimal();
        // By hand: 35 = 4,000 + 500; 36 = 9,500; 41 = 3,000; 42 = 4,500 + 9,500 + 200 - 3,000 = 11,200.
        Assert.Equal(4500m, Line("line35"));
        Assert.Equal(9500m, Line("purchases"));
        Assert.Equal(3000m, Line("line41"));
        Assert.Equal(11200m, Line("line42"));
        Assert.Equal("1200", info.GetProperty("inventoryAccounts").GetString());
        Assert.Equal(999m, Line("openingInventory"));
        Assert.Equal(111m, Line("closingInventory"));

        var map = await RowsAsync(host, "schedule-c-map");
        Assert.Equal("11200.00", map.Single(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS")[5].Replace(",", ""));
        Assert.Equal("18800.00", map.Single(r => r[2] == "SCHC-5")[5].Replace(",", ""));
        Assert.Equal("0.00", map.Single(r => r[3] == "Difference")[4]);
        var taxLines = await RowsAsync(host, "tax-lines");
        Assert.Equal("11200.00", taxLines.Single(r => r[1].StartsWith("Line 4 after Part III", StringComparison.Ordinal))[2]);
        var trial = await host.GetAsync("/api/reports/trial-balance?year=2026&format=json");
        Assert.DoesNotContain(trial.GetProperty("warnings").EnumerateArray(), w => (w.GetString() ?? "").Contains("does not balance", StringComparison.Ordinal));

        // The typed 999 and 111 differ from the account, and the report says so, in the CPA packet too.
        var warnings = await WarningsAsync(host, "tax-lines");
        Assert.Contains(warnings, w => w.Contains("999.00 for line 35", StringComparison.Ordinal) && w.Contains("4500.00", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("111.00 for line 41", StringComparison.Ordinal) && w.Contains("3000.00", StringComparison.Ordinal));
        Assert.DoesNotContain(warnings, w => w.Contains(CountHint, StringComparison.Ordinal));
        var packet = await host.PostRawAsync("/api/exports/cpa-packet", new { taxYear = 2026 });
        using var zip = new ZipArchive(await packet.Content.ReadAsStreamAsync());
        using var readme = new StreamReader(zip.Entries.Single(e => e.Name.StartsWith("README", StringComparison.OrdinalIgnoreCase)).Open());
        Assert.Contains("999.00 for line 35", await readme.ReadToEndAsync());
    }

    [Fact]
    public async Task Goods_bought_with_no_year_end_count_warn_that_cost_of_goods_sold_is_zero()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await PostAsync(host, "1200", "1000", 9500m);

        foreach (var view in new[] { "tax-lines", "schedule-c-map" })
            Assert.Contains(await WarningsAsync(host, view), w => w.StartsWith("Cost of goods sold is 0.00", StringComparison.Ordinal) && w.Contains(CountHint, StringComparison.Ordinal));
        var info = await host.GetAsync("/api/reports/cost-of-goods?year=2026");
        Assert.Contains(info.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains(CountHint, StringComparison.Ordinal));

        await PostAsync(host, "5000", "1200", 8000m, "2026-12-31");
        Assert.DoesNotContain(await WarningsAsync(host, "tax-lines"), w => w.Contains(CountHint, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_negative_line_41_warns()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await PostAsync(host, "5000", "1200", 100m);

        Assert.Contains(await WarningsAsync(host, "tax-lines"), w => w.StartsWith("Inventory at end of year (line 41) is below zero", StringComparison.Ordinal) && w.Contains(CountHint, StringComparison.Ordinal));
        var info = await host.GetAsync("/api/reports/cost-of-goods?year=2026");
        Assert.Contains(info.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("below zero", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Books_that_never_touch_inventory_keep_the_typed_figures()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await PostAsync(host, "5000", "1000", 9500m);
        await host.PutAsync("/api/reports/cost-of-goods?year=2026", new { openingInventory = 4000m, closingInventory = 3000m });
        var info = await host.GetAsync("/api/reports/cost-of-goods?year=2026");
        Assert.Equal(10500m, info.GetProperty("line42").GetDecimal());
        Assert.Equal(4000m, info.GetProperty("line35").GetDecimal());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, info.GetProperty("inventoryAccounts").ValueKind);
    }

    private static async Task<Guid> IdAsync(TestHost host, string code) =>
        (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static async Task PostAsync(TestHost host, string debit, string credit, decimal amount, string date = "2026-02-10")
    {
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date, memo = "Sample entry",
            lines = new[]
            {
                new { accountId = await IdAsync(host, debit), amount },
                new { accountId = await IdAsync(host, credit), amount = -amount },
            },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid().ToString("D", CultureInfo.InvariantCulture)}/post");
    }

    private const string CountHint = "post your year-end count against Cost of Goods Sold (5000)";

    private static async Task<List<string>> WarningsAsync(TestHost host, string view) =>
        (await host.GetAsync($"/api/reports/{view}?taxYear=2026&format=json")).GetProperty("warnings")
            .EnumerateArray().Select(w => w.GetString()!).ToList();

    private static async Task<List<string[]>> RowsAsync(TestHost host, string view)
    {
        var answer = await host.GetAsync($"/api/reports/{view}?taxYear=2026&format=json");
        return (answer.TryGetProperty("report", out var report) ? report : answer).GetProperty("rows")
            .EnumerateArray().Select(r => r.EnumerateArray().Select(c => c.GetString() ?? "").ToArray()).ToList();
    }
}
