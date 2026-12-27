using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>S corporation books through the real HTTP host: new ones, and older ones caught up on open.</summary>
public sealed class SCorporationBooksRouteTests : IDisposable
{
    private const string Passphrase = "fake passphrase for tests";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-scorp", Guid.NewGuid().ToString("N"));

    public SCorporationBooksRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // BG-125: employer payroll taxes go on line 12.
    [Theory]
    [InlineData(null, "1120S-12")] // new books
    [InlineData("1120S-NONE", "1120S-12")] // books seeded before the change
    [InlineData("1120S-8", "1120S-8")] // a line the user chose is kept
    public async Task Employer_payroll_taxes_land_on_line_12_unless_the_user_chose_a_line(string? storedBefore, string line)
    {
        if (storedBefore is not null)
            await OlderBooksAsync(async db => (await db.Accounts.SingleAsync(a => a.Code == "5630")).TaxLineId = storedBefore);

        await using var host = storedBefore is null ? await NewBooksAsync() : await ReopenAsync();
        await PostAsync(host, "5630", "1000", 100m);

        Assert.Equal("100.00", (await TaxLinesAsync(host)).Single(r => r[0] == line)[2]);
    }

    private async Task<TestHost> NewBooksAsync()
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind = "s-corporation" });
        await host.PostAsync("/api/vault/setup", new { passphrase = Passphrase });
        return host;
    }

    private async Task OlderBooksAsync(Func<OfflineCPADbContext, Task> change)
    {
        await using var old = await NewBooksAsync();
        await old.WithServicesAsync(async services =>
        {
            var db = services.GetRequiredService<OfflineCPADbContext>();
            await change(db);
            return await db.SaveChangesAsync();
        });
    }

    private async Task<TestHost> ReopenAsync()
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/vault/unlock", new { passphrase = Passphrase });
        return host;
    }

    private static async Task<Guid> IdAsync(TestHost host, string code) =>
        (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static async Task PostAsync(TestHost host, string debit, string credit, decimal amount)
    {
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-02-10", memo = "Sample entry",
            lines = new[]
            {
                new { accountId = await IdAsync(host, debit), amount },
                new { accountId = await IdAsync(host, credit), amount = -amount },
            },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");
    }

    private static async Task<List<string[]>> TaxLinesAsync(TestHost host)
    {
        var answer = await host.GetAsync("/api/reports/tax-lines?taxYear=2026&format=json");
        return (answer.TryGetProperty("report", out var report) ? report : answer).GetProperty("rows")
            .EnumerateArray().Select(r => r.EnumerateArray().Select(c => c.GetString() ?? "").ToArray()).ToList();
    }
}
