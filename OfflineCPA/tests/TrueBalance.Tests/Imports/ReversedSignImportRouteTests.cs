using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Imports;

/// <summary>BG-305 from fresh books: money out printed as plus, and a first row that has no balance yet.</summary>
public sealed class ReversedSignImportRouteTests : IDisposable
{
    private const string Csv = "Date,Description,Amount,Balance\n2026-06-14,Pending shop,5.00,\n2026-06-15,Sample shop,10.00,110.00\n"
        + "2026-06-16,Sample shop two,25.00,85.00\n2026-06-17,Client payment,-45.00,130.00\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-reversed-sign", Guid.NewGuid().ToString("N"));

    public ReversedSignImportRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task The_printed_balances_pick_the_signs_and_the_books_add_up()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var (bank, income, expense) = (await host.FirstAccountAsync("asset"), await host.FirstAccountAsync("revenue"), await host.FirstAccountAsync("expense"));
        var batch = await host.QueueCsvAsync(Csv);

        var preview = await host.GetAsync($"/api/imports/{batch}/layout-preview?bankAccountId={bank}&bankName=Sample%20Bank");
        Assert.Equal("signedReversed", preview.GetProperty("layout").GetProperty("amountLayout").GetString(), ignoreCase: true);
        Assert.Equal("notAvailable", preview.GetProperty("balanceCheck").GetString(), ignoreCase: true);
        Assert.False(preview.GetProperty("balanceBacksIt").GetBoolean());

        await host.PostAsync($"/api/imports/{batch}/import", new { bankAccountId = bank, bankName = "Sample Bank", layout = preview.GetProperty("layout") });
        foreach (var row in (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Select(r => r.GetProperty("row")).ToList())
            await host.PostAsync($"/api/imports/rows/{row.GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = row.GetProperty("amount").GetDecimal() > 0 ? income : expense, reviewed = true });

        // By hand: out 5 + 10 + 25 = 40, in 45, so the bank is up 5 and the three accounts sum to zero.
        Assert.Equal(5m, await NetAsync(host, bank));
        Assert.Equal(40m, await NetAsync(host, expense));
        Assert.Equal(-45m, await NetAsync(host, income));
    }

    private static async Task<decimal> NetAsync(TestHost host, Guid account)
    {
        static decimal Of(JsonElement row, string side) => row.GetProperty(side) is { ValueKind: JsonValueKind.Number } n ? n.GetDecimal() : 0m;
        return (await host.GetAsync($"/api/ledger/accounts/{account}/register")).GetProperty("rows").EnumerateArray()
            .Sum(r => Of(r, "debit") - Of(r, "credit"));
    }
}
