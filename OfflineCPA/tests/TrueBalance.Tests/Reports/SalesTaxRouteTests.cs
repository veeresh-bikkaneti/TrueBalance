using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>TD-041, through the real HTTP host: tax charged to the buyer is owed, never income or expense.</summary>
public sealed class SalesTaxRouteTests : IDisposable
{
    private const string Excluded = "Sales tax imposed on the buyer and collected - not income or expense";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-salestax", Guid.NewGuid().ToString("N"));

    public SalesTaxRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_split_deposit_keeps_the_tax_out_of_line_1_and_remitting_it_is_not_an_expense()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var tax = await IdAsync(host, "2260");

        var paper = await host.UploadAsync("Date,Description,Amount\n2026-03-02,Sample sale,108.00\n2026-04-02,Sample remittance,-8.00\n", "sample.csv");
        var batch = await host.AddStatementAsync(paper, await IdAsync(host, "1000"));
        var rows = (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Select(r => r.GetProperty("row")).ToList();
        Guid Row(decimal amount) => rows.Single(r => r.GetProperty("amount").GetDecimal() == amount).GetProperty("id").GetGuid();

        var income = await IdAsync(host, "4000");
        await host.PostAsync($"/api/imports/rows/{Row(108m)}/post", new
        {
            categoryAccountId = income,
            reviewed = true,
            splitLines = new[] { new { categoryAccountId = income, amount = 100m }, new { categoryAccountId = tax, amount = 8m } },
        });
        var map = await MapAsync(host);
        Assert.Equal("100.00", map.Single(r => r[1] == "Subtotal" && r[2] == "SCHC-1")[5]);
        Assert.Equal("8.00", map.Single(r => r[3] == Excluded)[4]);

        await host.PostAsync($"/api/imports/rows/{Row(-8m)}/post", new { categoryAccountId = tax, reviewed = true });

        var balances = (await host.GetAsync("/api/ledger/balances")).EnumerateArray().ToList();
        Assert.Equal(0m, balances.Single(a => a.GetProperty("code").GetString() == "2260").GetProperty("balance").GetDecimal());
        map = await MapAsync(host);
        Assert.Equal("0.00", map.Single(r => r[2] == "SCHC-28")[5]);
        Assert.Equal("0.00", map.Single(r => r[3] == "Difference")[4]);
        var trial = await host.GetAsync("/api/reports/trial-balance?year=2026&format=json");
        Assert.DoesNotContain(trial.GetProperty("warnings").EnumerateArray(), w =>
            (w.GetString() ?? "").Contains("Cash basis", StringComparison.Ordinal)
            || (w.GetString() ?? "").Contains("does not balance", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Older_books_gain_2260_on_open_and_a_users_own_2260_is_left_alone(bool ownAccount)
    {
        await using (var old = await TestHost.OpenAsync(_root))
        {
            await old.WithServicesAsync(async services =>
            {
                var db = services.GetRequiredService<OfflineCPADbContext>();
                var seeded = await db.Accounts.SingleAsync(a => a.Code == "2260");
                if (ownAccount) { seeded.Name = "Sample own account"; seeded.Kind = null; }
                else db.Accounts.Remove(seeded);
                return await db.SaveChangesAsync();
            });
        }

        await using var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/vault/unlock", new { passphrase = "fake passphrase for tests" });
        var account = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == "2260");
        Assert.Equal(ownAccount ? "Sample own account" : "Sales Tax Payable", account.GetProperty("name").GetString());
        Assert.Equal(ownAccount ? null : "salesTaxPayable", account.GetProperty("accountKind").GetString());
    }

    private static async Task<Guid> IdAsync(TestHost host, string code) =>
        (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static async Task<List<string[]>> MapAsync(TestHost host) =>
        (await host.GetAsync("/api/reports/schedule-c-map?taxYear=2026&format=json")).GetProperty("report").GetProperty("rows")
            .EnumerateArray().Select(r => r.EnumerateArray().Select(c => c.GetString() ?? "").ToArray()).ToList();
}
