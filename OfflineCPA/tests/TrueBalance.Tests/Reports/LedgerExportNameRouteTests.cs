using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>
/// BG-290 follow-up: a person on the vendor list stays masked when the same name is typed in a
/// memo or reference, and a company stays readable. Real HTTP host, fresh books, no restart.
/// </summary>
public sealed class LedgerExportNameRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-ledger-names", Guid.NewGuid().ToString("N"));

    public LedgerExportNameRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_person_vendor_is_masked_in_ledger_memos_and_a_company_vendor_is_not()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        Guid Id(string code) => accounts.EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

        foreach (var name in new[] { "Sam Rivera", "Rivera Supply LLC" })
        {
            await host.PostAsync("/api/vendors", new { name, issue1099 = false });
            var draft = await host.PostAsync("/api/ledger/entries", new
            {
                date = "2026-06-15",
                memo = "Paid " + name + ".",
                reference = name.ToUpperInvariant(),
                lines = new[] { new { accountId = Id("5800"), amount = 40m }, new { accountId = Id("1000"), amount = -40m } },
            });
            await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");
        }

        var ledger = JsonSerializer.Serialize(await host.GetAsync("/api/reports/general-ledger?year=2026&format=json"));

        Assert.DoesNotContain("Sam Rivera", ledger, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[NAME fp:", ledger, StringComparison.Ordinal);
        Assert.Contains("Rivera Supply LLC", ledger, StringComparison.Ordinal);
        Assert.Contains("RIVERA SUPPLY LLC", ledger, StringComparison.Ordinal);
    }
}
