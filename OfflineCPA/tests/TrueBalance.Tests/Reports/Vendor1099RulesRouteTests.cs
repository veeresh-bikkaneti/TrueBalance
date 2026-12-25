using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>TD-044, TD-045, TD-085 through the real HTTP host from fresh books.</summary>
public sealed class Vendor1099RulesRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-1099", Guid.NewGuid().ToString("N"));

    public Vendor1099RulesRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Corporations_are_exempt_unless_attorneys_and_line_11_is_cross_checked()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        Guid Id(string code) => accounts.EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

        async Task Pay(Guid? vendorId, decimal amount)
        {
            var draft = await host.PostAsync("/api/ledger/entries", new
            {
                date = "2026-02-10",
                memo = "Sample contract work",
                lines = new[] { new { accountId = Id("5300"), amount }, new { accountId = Id("1000"), amount = -amount } },
            });
            var entry = draft.GetProperty("id").GetGuid();
            await host.PostAsync($"/api/ledger/entries/{entry}/post");
            if (vendorId is { } vendor)
                await host.PostAsync($"/api/vendors/{vendor}/payments", new { payments = new[] { new { entryId = entry, paidBy = "bankOrCash" } } });
        }

        async Task<Guid> Vendor(string name, bool attorney) => (await host.PostAsync("/api/vendors", new
        {
            name, issue1099 = true,
            tax = new { businessType = "cCorporation", paymentKind = "services", isAttorney = attorney, w9ReceivedOn = "2026-01-15" },
        })).GetProperty("id").GetGuid();

        await Pay(await Vendor("Sample Supply Co", false), 2500m);
        await Pay(await Vendor("Sample Law Group LLC", true), 2800m);
        await Pay(null, 100m);

        var summary = await host.GetAsync("/api/vendors/1099?year=2026");
        var statuses = summary.GetProperty("vendors").EnumerateArray()
            .Select(v => v.GetProperty("status").GetString()).Order().ToArray();
        Assert.Equal(new[] { "Exempt: corporation", "Needs a 1099" }, statuses);

        var labor = await host.GetAsync("/api/vendors/contract-labor?year=2026");
        Assert.Equal(5400m, labor.GetProperty("total").GetDecimal());
        Assert.Contains(labor.GetProperty("rows").EnumerateArray(),
            r => r.GetProperty("status").GetString() == "No vendor linked" && r.GetProperty("amount").GetDecimal() == 100m);
    }
}
