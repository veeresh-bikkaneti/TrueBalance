using System.Text.Json;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// W9: a bank CSV that prints money out as plus, added through the Paper inbox from fresh books.
/// The printed balances give the swap away, so nobody gets to call it "passed".
/// </summary>
public sealed class SwappedSignRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-swapped-sign", Guid.NewGuid().ToString("N"));

    public SwappedSignRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Theory]
    [InlineData("")] // the QA file: the first line prints no balance
    [InlineData("1600.00")]
    public async Task Swapped_signs_never_pass_and_never_reach_the_books(string firstBalance)
    {
        await using var host = await TestHost.OpenAsync(_root);
        var csv = "Date,Description,Amount,Balance\n2026-03-02,Paper purchase,30.00," + firstBalance
            + "\n2026-03-03,Customer deposit,-400.00,2000.00\n2026-03-05,Software fee,60.00,1940.00"
            + "\n2026-03-09,Postage,15.00,1925.00\n2026-03-10,Customer deposit two,-100.00,2025.00\n";
        var paper = await host.UploadAsync(csv, "rev.csv");
        await host.PostAsync($"/api/papers/{paper}/kind", new { kindId = "statement" });
        await MapAsync(host, paper, null);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();

        var before = await BalanceAsync(host, $"/api/papers/{paper}/review");
        var picked = await BalanceAsync(host, $"/api/papers/{paper}/review?bankAccountId={bank}");
        var add = await host.PostResponseAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
        var stored = string.Join(' ', (await StoredAsync(host)).Select(r => $"{r.Amount:0.00}@{(r.Account == bank ? "1000" : "other")}"));
        Assert.Equal("notChecked/warning/400/", $"{before}/{picked}/{(int)add.StatusCode}/{stored}");
        Assert.Contains("signs look swapped", await add.Content.ReadAsStringAsync());

        await MapAsync(host, paper, new { amountLayout = "SignedReversed" });
        Assert.NotEqual("warning", await BalanceAsync(host, $"/api/papers/{paper}/review?bankAccountId={bank}"));
        await host.PostAsync($"/api/papers/{paper}/add", new { bankAccountId = bank });
        Assert.Equal([(-30m, bank), (400m, bank), (-60m, bank), (-15m, bank), (100m, bank)], await StoredAsync(host));
    }

    /// <summary>The 145.00 case: 200 in and 55 out, filed under a bank that already saved swapped signs.</summary>
    [Fact]
    public async Task Saved_swapped_signs_never_turn_a_normal_file_around()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var bank = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "1000").GetProperty("accountId").GetGuid();
        const string swapped = "Date,Description,Amount,Balance\n2026-03-02,Paper purchase,30.00,1600.00\n2026-03-03,Customer deposit,-400.00,2000.00\n";
        const string normal = "Date,Description,Amount,Balance\n2026-04-01,Sale X,80.00,\n2026-04-02,Rent share,-45.00,\n"
            + "2026-04-03,Sale Y,120.00,3000.00\n2026-04-04,Bank fee,-10.00,2990.00\n";
        async Task<HttpResponseMessage> ImportAsync(string csv, object? layout)
            => await host.PostResponseAsync($"/api/imports/{await host.QueueCsvAsync(csv)}/import",
                new { bankAccountId = bank, bankName = "Sample", layout });
        Assert.Equal(200, (int)(await ImportAsync(swapped, new { amountLayout = "SignedReversed" })).StatusCode);

        var saved = await ImportAsync(normal, null);
        var stored = (await StoredAsync(host)).Where(r => r.Amount is not (-30m or 400m)).ToList();
        Assert.Equal("400/", $"{(int)saved.StatusCode}/{string.Join(' ', stored.Select(r => r.Amount))}");
        Assert.Contains("signs look swapped", await saved.Content.ReadAsStringAsync());

        Assert.Equal(200, (int)(await ImportAsync(normal + "\n", new { amountLayout = "Signed" })).StatusCode);
        Assert.Equal([(-30m, bank), (400m, bank), (80m, bank), (-45m, bank), (120m, bank), (-10m, bank)], await StoredAsync(host));
    }

    /// <summary>What the books' staging table holds: signed amount and account, in file order.</summary>
    private static Task<List<(decimal Amount, Guid Account)>> StoredAsync(TestHost host)
        => host.WithServicesAsync(async services =>
            (await services.GetRequiredService<OfflineCPADbContext>().StagedRows.AsNoTracking().ToListAsync())
                .OrderBy(r => r.Date).ThenBy(r => r.RowNumber).Select(r => (r.Amount, r.BankAccountId)).ToList());

    private static Task<JsonElement> MapAsync(TestHost host, Guid paper, object? options)
        => host.PostAsync($"/api/papers/{paper}/template", new
        {
            templateId = (Guid?)null,
            name = "Bank layout",
            fieldMap = new Dictionary<string, object?>
            {
                ["date"] = new { column = 0 }, ["description"] = new { column = 1 },
                ["amount"] = new { column = 2 }, ["balance"] = new { column = 3 },
            },
            options,
        });

    private static async Task<string?> BalanceAsync(TestHost host, string route)
        => (await host.GetAsync(route)).GetProperty("checks").EnumerateArray()
            .Single(c => c.GetProperty("title").GetString() == "Balance adds up").GetProperty("status").GetString();
}
