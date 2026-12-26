using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>TD-083, through the real HTTP host from fresh books: line 9 is standard-rate mileage plus parking and tolls.</summary>
public sealed class ScheduleCLine9RouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-line9", Guid.NewGuid().ToString("N"));

    public ScheduleCLine9RouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Line_9_takes_mileage_and_parking_and_leaves_fuel_out()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await host.GetAsync("/api/ledger/accounts");
        Guid Id(string code) => accounts.EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

        foreach (var (code, amount) in new[] { ("5200", 240.00m), ("5210", 36.00m) })
        {
            var draft = await host.PostAsync("/api/ledger/entries", new
            {
                date = "2026-02-10",
                memo = "Sample car cost",
                lines = new[] { new { accountId = Id(code), amount }, new { accountId = Id("1000"), amount = -amount } },
            });
            await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");
        }
        await host.PostAsync("/api/mileage", new
        {
            date = "2026-03-04", purpose = "Sample errand", miles = 100m, startOdometer = 0m, endOdometer = 0m,
            destination = "Sample supplier", startingPoint = "Shop", vehicle = "Van 1", tripType = "Business",
        });

        var map = await host.GetAsync("/api/reports/schedule-c-map?year=2026&format=json");
        var rows = map.GetProperty("report").GetProperty("rows").EnumerateArray()
            .Select(r => r.EnumerateArray().Select(c => c.GetString() ?? string.Empty).ToArray()).ToList();

        var line9 = rows.Single(r => r[1] == "Subtotal" && r[2] == "SCHC-9");
        Assert.Equal(("276.00", "108.50"), (line9[4], line9[5]));
        Assert.Contains(rows, r => r[0] == "5200" && r[5] == "0.00");
        Assert.Contains(rows, r => r[3] == "Difference" && r[4] == "0.00");
    }
}
