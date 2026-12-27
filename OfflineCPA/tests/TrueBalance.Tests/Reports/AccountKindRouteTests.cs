using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>TD-088, through the real HTTP host: an added account can be told what it holds, and the reports follow at once.</summary>
public sealed class AccountKindRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-w10", Guid.NewGuid().ToString("N"));

    public AccountKindRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Setting_a_kind_moves_the_account_on_the_year_end_list()
    {
        await using var host = await TestHost.OpenAsync(_root);
        await host.PostAsync("/api/ledger/accounts", new { code = "1610", name = "Shop equipment", type = "asset" });
        await PostAsync(host, "1610", 700m);
        var row = Assert.Single((await host.GetAsync("/api/ledger/account-kinds")).EnumerateArray(), a => a.GetProperty("code").GetString() == "1610");
        Assert.Equal("notSure", row.GetProperty("kind").GetString());
        Assert.Equal(["bank", "receivable", "inventory", "fixedAsset", "accumulatedDepreciation", "notSure"],
            row.GetProperty("choices").EnumerateArray().Select(c => c.GetString()));
        var url = $"/api/ledger/accounts/{row.GetProperty("accountId").GetGuid()}/kind";
        Assert.Contains("700.00", NotSure(await MapAsync(host)));

        Assert.Equal(HttpStatusCode.BadRequest, (await host.PutResponseAsync(url, new { kind = "creditCard" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.PutResponseAsync(url, new { kind = "fixedAsset" })).StatusCode);

        Assert.DoesNotContain("700.00", NotSure(await MapAsync(host)));
        Assert.Contains("kind changed from NotSure to FixedAsset", (await host.GetAsync("/api/ledger/audit")).GetRawText());
    }

    [Fact]
    public async Task A_built_in_account_keeps_its_kind()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().Single(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PutResponseAsync($"/api/ledger/accounts/{bank}/kind", new { kind = "inventory" })).StatusCode);
    }

    private static string NotSure(List<string[]> rows) => string.Join('|', rows.Single(r => r[3].StartsWith("Not sure what this is", StringComparison.Ordinal)));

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
