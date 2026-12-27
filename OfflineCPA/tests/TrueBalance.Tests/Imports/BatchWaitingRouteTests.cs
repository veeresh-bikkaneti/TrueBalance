using TrueBalance.Tests.Contract;
using Domain.Enums;
using Domain.Ledger;

namespace TrueBalance.Tests.Imports;

/// <summary>BG-303, through the real HTTP host: the batch list says how many lines still wait. BG-308: the card hint survives a blank first balance.</summary>
public sealed class BatchWaitingRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-w10", Guid.NewGuid().ToString("N"));

    public BatchWaitingRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_batch_counts_down_to_nothing_as_its_lines_are_posted()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().ToList();
        Guid Id(string code) => accounts.Single(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();
        var batch = await host.QueueCsvAsync("Date,Description,Amount,Balance\n2026-04-03,Sale Y,120.00,3000.00\n2026-04-04,Bank fee,-10.00,2990.00\n");
        await host.PostAsync($"/api/imports/{batch}/import", new { bankAccountId = Id("1000"), bankName = "Sample", layout = new { amountLayout = "Signed" } });
        Assert.Equal(2, await WaitingAsync(host));

        foreach (var row in (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray())
        {
            await host.PostAsync($"/api/imports/rows/{row.GetProperty("row").GetProperty("id").GetGuid()}/post",
                new { categoryAccountId = Id("4000"), reviewed = true });
        }

        Assert.Equal(0, await WaitingAsync(host));
    }

    [Fact]
    public void A_card_file_with_no_first_balance_still_reads_as_an_amount_owed()
    {
        var rows = new List<(decimal, decimal?)> { (-5m, null), (-10m, 110m), (-25m, 135m) };
        Assert.True(SignReader.Read(rows, BalanceMeaning.Available, AccountType.Liability).SignsSwapped);
    }

    private static async Task<int> WaitingAsync(TestHost host)
        => Assert.Single((await host.GetAsync("/api/imports")).EnumerateArray()).GetProperty("waiting").GetInt32();
}
