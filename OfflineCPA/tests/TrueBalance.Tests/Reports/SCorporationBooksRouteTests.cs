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

    // Meals are generally 50% deductible, so an S corporation needs an account that says so.
    [Theory]
    [InlineData("new", "6300")]
    [InlineData("older", "6300")]
    [InlineData("own 6300", "6301")] // the user's own account keeps its code
    public async Task Meals_count_at_half_and_travel_is_there(string books, string mealsCode)
    {
        if (books != "new")
        {
            await OlderBooksAsync(async db =>
            {
                var meals = await db.Accounts.SingleAsync(a => a.Code == "6300");
                db.Accounts.Remove(await db.Accounts.SingleAsync(a => a.Code == "6400"));
                if (books == "older") db.Accounts.Remove(meals);
                else { meals.Name = "Sample own account"; meals.IsMeals = false; }
            });
        }

        await using var host = books == "new" ? await NewBooksAsync() : await ReopenAsync();
        await PostAsync(host, mealsCode, "1000", 100m);
        await PostAsync(host, "6400", "1000", 40m);

        var rows = await TaxLinesAsync(host);
        Assert.Equal("90.00", rows.Single(r => r[0] == "1120S-20")[2]); // 50 of the meals, all 40 of the travel
        var map = await host.GetAsync("/api/reports/schedule-c-map?taxYear=2026&format=json");
        var note = map.GetProperty("report").GetProperty("rows").EnumerateArray()
            .Select(r => r[1].GetString()!).Single(text => text.StartsWith("Meals are recorded", StringComparison.Ordinal));
        Assert.Contains("Form 1120-S line 20", note);
        Assert.DoesNotContain("Schedule C", note);
    }

    // The cash-basis warning and the pickers read account kinds, so S corporation accounts need them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Open_receivables_and_bills_warn_on_cash_basis(bool olderBooks)
    {
        if (olderBooks)
        {
            await OlderBooksAsync(async db =>
            {
                foreach (var account in await db.Accounts.ToListAsync()) account.Kind = null;
                (await db.Accounts.SingleAsync(a => a.Code == "2100")).Kind = Domain.Enums.AccountKind.NotSure; // the user's choice
            });
        }

        await using var host = olderBooks ? await ReopenAsync() : await NewBooksAsync();
        await PostAsync(host, "5000", "2000", 70m);
        var report = await host.GetAsync("/api/reports/trial-balance?year=2026&format=json");
        Assert.Contains(report.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.StartsWith("Cash basis", StringComparison.Ordinal));

        await PostAsync(host, "2000", "1000", 70m);
        await PostAsync(host, "1100", "4000", 30m);
        report = await host.GetAsync("/api/reports/trial-balance?year=2026&format=json");
        Assert.Contains(report.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.StartsWith("Cash basis", StringComparison.Ordinal));

        var kinds = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .ToDictionary(a => a.GetProperty("code").GetString()!, a => a.GetProperty("accountKind").GetString());
        Assert.Equal("bank", kinds["1000"]);
        Assert.Equal("startingBalances", kinds["3100"]);
        Assert.Equal(olderBooks ? "notSure" : "loan", kinds["2100"]);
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
