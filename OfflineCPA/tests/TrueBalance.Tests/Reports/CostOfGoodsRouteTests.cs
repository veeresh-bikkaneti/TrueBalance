using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>TD-084, through the real HTTP host: Part III feeds line 4, ties out, and never posts.</summary>
public sealed class CostOfGoodsRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-w10", Guid.NewGuid().ToString("N"));

    public CostOfGoodsRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Part_three_feeds_line_4_and_the_tie_out_stays_at_zero()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await PostAsync(host, "4000", -20000m);
        await PostAsync(host, "5000", 9500m);
        var before = await host.GetAsync("/api/ledger/balances");

        var save = await host.PutResponseAsync("/api/reports/cost-of-goods?year=2026", new
        {
            method = "cost", methodChanged = false, openingInventory = 4000m, labor = 1200m, materials = 300m, otherCosts = 0m, closingInventory = 3000m,
        });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        var info = await host.GetAsync("/api/reports/cost-of-goods?year=2026");
        Assert.True(info.GetProperty("applies").GetBoolean());
        Assert.Equal(9500m, info.GetProperty("purchases").GetDecimal());
        Assert.Equal("cost", info.GetProperty("method").GetString());

        // By hand: 4,000 + 9,500 + 1,200 + 300 = 15,000; less 3,000 = 12,000. 20,000 - 12,000 = 8,000.
        var rows = await MapAsync(host);
        Assert.Equal(["9500.00", "12000.00"], rows.Single(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS")[4..6].Select(Plain));
        Assert.Equal("8000.00", Plain(rows.Single(r => r[2] == "SCHC-5")[5]));
        // TD-093: the panel's lines 40 and 42 are the server's, so they are the report's line 4.
        Assert.Equal(15000m, info.GetProperty("line40").GetDecimal());
        Assert.Equal("12000.00", info.GetProperty("line42").GetDecimal().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("8000.00", Plain(rows.Single(r => r[3] == "Line 29 per this tie-out")[4]));
        Assert.Equal("0.00", rows.Single(r => r[3] == "Difference")[4]);
        Assert.Equal(before.GetRawText(), (await host.GetAsync("/api/ledger/balances")).GetRawText());

        // The CPA packet carries this report and not the map, so it has to name the line 4 to file.
        async Task<string[]?> PacketLineAsync(string more) => Rows(await host.GetAsync($"/api/reports/tax-lines?taxYear=2026{more}&format=json"))
            .SingleOrDefault(r => r[1].StartsWith("Line 4 after Part III", StringComparison.Ordinal));
        Assert.Equal("12000.00", Plain((await PacketLineAsync(""))![2]));
        Assert.Null(await PacketLineAsync("&quarter=1"));

        // A quarter keeps to the posted books: whole-year inventory does not belong in it.
        Assert.Equal("9500.00", Plain((await MapAsync(host, "&quarter=1")).Single(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS")[5]));
        var next = await host.GetAsync("/api/reports/cost-of-goods?year=2027");
        Assert.False(next.GetProperty("applies").GetBoolean()); // no 2027 form on file yet
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.005)]
    public async Task Part_three_refuses_amounts_the_form_cannot_hold(double labor)
    {
        await using var host = await TestHost.OpenAsync(_root);
        var save = await host.PutResponseAsync("/api/reports/cost-of-goods?year=2026", new { labor = (decimal)labor });
        Assert.Equal(HttpStatusCode.BadRequest, save.StatusCode);
    }

    [Fact]
    public async Task Inventory_with_no_posted_purchases_still_reaches_line_4()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await PostAsync(host, "4000", -1000m);
        await host.PutResponseAsync("/api/reports/cost-of-goods?year=2026", new { openingInventory = 500m, closingInventory = 100m });
        var rows = await MapAsync(host);
        Assert.Equal("400.00", rows.Single(r => r[1] == "Subtotal" && r[2] == "SCHC-COGS")[5]);
        Assert.Equal("0.00", rows.Single(r => r[3] == "Difference")[4]);
    }

    private static string Plain(string amount) => amount.Replace(",", "");

    private static async Task PostAsync(TestHost host, string code, decimal amount)
    {
        var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
        Guid Id(string c) => accounts.Single(a => a.GetProperty("code").GetString() == c).GetProperty("accountId").GetGuid();
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-02-10", memo = "Sample entry",
            lines = new[] { new { accountId = Id(code), amount }, new { accountId = Id("1000"), amount = -amount } },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");
    }

    private static async Task<List<string[]>> MapAsync(TestHost host, string more = "")
        => Rows(await host.GetAsync($"/api/reports/schedule-c-map?taxYear=2026{more}&format=json"));

    private static List<string[]> Rows(JsonElement answer) => (answer.TryGetProperty("report", out var report) ? report : answer)
        .GetProperty("rows").EnumerateArray().Select(r => r.EnumerateArray().Select(c => c.GetString() ?? "").ToArray()).ToList();
}
