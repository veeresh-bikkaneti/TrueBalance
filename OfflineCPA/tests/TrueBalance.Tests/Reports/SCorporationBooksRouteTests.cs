using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Reports;

/// <summary>S corporation books through the real HTTP host: new ones, and older ones caught up on open.</summary>
[Collection("BackupSwapSeams")] // one test here confirms a restore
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

    [Fact]
    public async Task A_restored_older_backup_is_caught_up_without_a_restart()
    {
        await using var host = await NewBooksAsync();
        await host.WithServicesAsync(async services =>
        {
            var db = services.GetRequiredService<OfflineCPADbContext>();
            db.Accounts.RemoveRange(await db.Accounts.Where(a => a.Code == "1200" || a.Code == "6300").ToListAsync());
            foreach (var account in await db.Accounts.ToListAsync()) account.Kind = null;
            (await db.Accounts.SingleAsync(a => a.Code == "5630")).TaxLineId = "1120S-NONE";
            return await db.SaveChangesAsync();
        });
        var folder = _root + "-files";
        Directory.CreateDirectory(folder);
        try
        {
            await host.PutAsync("/api/backups/folder", new { folder });
            var made = await host.PostAsync("/api/backups");
            var opened = await host.PostAsync("/api/backups/restore/open",
                new { fileName = made.GetProperty("fileName").GetString(), secret = Passphrase, recovery = false });
            await host.PostAsync($"/api/backups/restore/{opened.GetProperty("restoreId").GetString()}/confirm",
                new { confirmation = "RESTORE" });
            if ((await host.GetRawAsync("/api/ledger/accounts")).StatusCode != System.Net.HttpStatusCode.OK)
                await host.PostAsync("/api/vault/unlock", new { passphrase = Passphrase });

            var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
                .ToDictionary(a => a.GetProperty("code").GetString()!);
            Assert.True(accounts.ContainsKey("1200"));
            Assert.True(accounts.ContainsKey("6300"));
            Assert.Equal("bank", accounts["1000"].GetProperty("accountKind").GetString());
            await PostAsync(host, "5630", "1000", 100m);
            Assert.Equal("100.00", (await TaxLinesAsync(host)).Single(r => r[0] == "1120S-12")[2]);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    // The card pickers need one, and a shareholder loan owed to the company is not a "loan" taken out.
    [Theory]
    [InlineData("new", "2300")]
    [InlineData("older", "2300")]
    [InlineData("own 2300", "2301")]
    public async Task There_is_a_credit_card_account_and_the_shareholder_loan_has_no_loan_kind(string books, string cardCode)
    {
        if (books != "new")
        {
            await OlderBooksAsync(async db =>
            {
                var card = await db.Accounts.SingleAsync(a => a.Code == "2300");
                if (books == "older") db.Accounts.Remove(card);
                else { card.Name = "Sample own account"; card.Kind = null; }
                db.Accounts.Remove(await db.Accounts.SingleAsync(a => a.Code == "1300"));
            });
        }

        await using var host = books == "new" ? await NewBooksAsync() : await ReopenAsync();
        var accounts = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .ToDictionary(a => a.GetProperty("code").GetString()!);

        Assert.Equal("creditCard", accounts[cardCode].GetProperty("accountKind").GetString());
        Assert.Equal("notSure", accounts["1300"].GetProperty("accountKind").GetString());
    }

    [Fact]
    public async Task An_older_book_does_not_get_a_second_account_under_a_name_the_user_has()
    {
        await OlderBooksAsync(async db =>
        {
            var stock = await db.Accounts.SingleAsync(a => a.Code == "1200");
            stock.Code = "1250";
        });

        await using var host = await ReopenAsync();

        var codes = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Where(a => a.GetProperty("name").GetString() == "Inventory").Select(a => a.GetProperty("code").GetString());
        Assert.Equal(new[] { "1250" }, codes);
    }

    [Fact]
    public async Task Setting_up_again_as_another_kind_is_refused_and_changes_nothing()
    {
        await using var host = await NewBooksAsync();
        var before = (await host.GetAsync("/api/books/settings")).GetProperty("current").GetRawText();

        var response = await host.PostResponseAsync("/api/books/setup", new { kind = "sole-proprietor", businessName = "Other Name" });

        Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("already set up", await TestHost.BodyAsync(response), StringComparison.Ordinal);
        Assert.Equal(before, (await host.GetAsync("/api/books/settings")).GetProperty("current").GetRawText());
    }

    [Theory]
    [InlineData("sole-proprietor", true)]
    [InlineData("s-corporation", false)]
    public async Task The_cpa_packet_holds_the_chart_of_accounts_and_the_schedule_c_map_only_where_filed(string kind, bool scheduleC)
    {
        await using var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind });
        await host.PostAsync("/api/vault/setup", new { passphrase = Passphrase });

        var bytes = await host.WithServicesAsync(s => s.GetRequiredService<Application.Interfaces.ICpaPacketExporter>().BuildPacketAsync(2026));

        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes), System.IO.Compression.ZipArchiveMode.Read);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("chart-of-accounts.xlsx", names);
        using var reader = new StreamReader(zip.GetEntry("chart-of-accounts.csv")!.Open());
        var csv = await reader.ReadToEndAsync();
        Assert.StartsWith("Code,Name,Type,Tax line,Status", csv, StringComparison.Ordinal);
        Assert.Contains("\n1000,", csv, StringComparison.Ordinal);
        Assert.Equal(scheduleC, names.Contains("schedule-c-map.csv"));
        Assert.Equal(scheduleC, names.Contains("schedule-c-map.xlsx"));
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
