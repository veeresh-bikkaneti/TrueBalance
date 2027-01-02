using System.Net;
using System.Text.Json;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Payroll;

/// <summary>
/// BG-376 through the real HTTP host on fresh books, for both charts: sole proprietor (wages 6410, employer tax 6430) and
/// S corporation (wages 5200, employer tax 5630). The figures are the fixture in docs/plans/w17/BG-376.md: two people, four
/// quarters, a Form 941 deposit of 4,048 a quarter and Form 940 of 84. Names are synthetic.
/// </summary>
public sealed class PayrollYearRouteTests : IDisposable
{
    private static readonly DateOnly[] PayDates = { new(2026, 3, 31), new(2026, 6, 30), new(2026, 9, 30), new(2026, 12, 31) };
    private static readonly DateOnly Paid = new(2026, 12, 31);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-payroll-year", Guid.NewGuid().ToString("N"));

    public PayrollYearRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<TestHost> BooksAsync(string kind)
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    [Theory]
    [InlineData("sole-proprietor")]
    [InlineData("s-corporation")]
    public async Task The_fixture_totals_match_the_posted_runs_on_both_charts(string kind)
    {
        await using var host = await BooksAsync(kind);
        await PostFixtureAsync(host, kind);

        var year = await YearAsync(host);

        Assert.Equal(8, year.GetProperty("runCount").GetInt32());
        Assert.Equal(64000m, year.GetProperty("wagesPaid").GetDecimal());
        var a = Person(year, "Shareholder A");
        Assert.Equal(40000m, a.GetProperty("box1Wages").GetDecimal());
        Assert.Equal(4000m, a.GetProperty("box2FederalWithheld").GetDecimal());
        Assert.Equal(2480m, a.GetProperty("box4SocialSecurityWithheld").GetDecimal());
        Assert.Equal(580m, a.GetProperty("box6MedicareWithheld").GetDecimal());
        Assert.False(a.GetProperty("needsDetails").GetBoolean());
        Assert.Equal(24000m, Person(year, "Employee B").GetProperty("box1Wages").GetDecimal());
        for (var q = 1; q <= 4; q++)
        {
            var row = Quarter(year, q);
            Assert.Equal(16000m, row.GetProperty("wages").GetDecimal());
            Assert.Equal(1600m, row.GetProperty("federalWithheld").GetDecimal());
            Assert.Equal(2448m, row.GetProperty("socialSecurityAndMedicare").GetDecimal());
            Assert.Equal(4048m, row.GetProperty("form941Deposit").GetDecimal());
            Assert.True(row.GetProperty("matches").GetBoolean());
        }
        Assert.Equal(84m, year.GetProperty("form940Total").GetDecimal());
        Assert.Equal(4048m * 4 + 84m, year.GetProperty("totalOwed").GetDecimal());
    }

    [Theory]
    [InlineData("sole-proprietor")]
    [InlineData("s-corporation")]
    public async Task Paying_the_q4_deposit_clears_its_three_accounts_and_leaves_q1_to_q3_owed(string kind)
    {
        await using var host = await BooksAsync(kind);
        await PostFixtureAsync(host, kind);
        var bank = await AccountAsync(host, "1000");
        var body = await PaymentBodyAsync(host, "941", 2026, 4, bank, Paid,
            new[] { ("2210", 1600m), ("2230", 1984m), ("2240", 464m) }, "new");
        var before = await EntryCountAsync(host);

        var preview = await host.PostAsync("/api/payroll/taxes/preview", body);
        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(4048m, preview.GetProperty("owed").GetDecimal());
        Assert.Equal(before, await EntryCountAsync(host));

        var saved = await host.PostAsync("/api/payroll/taxes", body);
        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(-4800m, await BalanceAsync(host, "2210"));

        var year = await YearAsync(host);
        Assert.Equal(0m, Quarter(year, 4).GetProperty("owed941").GetDecimal());
        Assert.Equal(4048m, Quarter(year, 1).GetProperty("owed941").GetDecimal());
        Assert.Equal(3 * 4048m + 84m, year.GetProperty("totalOwed").GetDecimal());
    }

    [Fact]
    public async Task Paying_more_than_is_owed_for_the_quarter_is_refused_and_sales_tax_is_never_paid_here()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostFixtureAsync(host, "sole-proprietor");
        var bank = await AccountAsync(host, "1000");
        var before = await EntryCountAsync(host);

        // Q3 is unpaid, so 4,048 is owed. 4,148 is more.
        var over = await host.PostResponseAsync("/api/payroll/taxes",
            await PaymentBodyAsync(host, "941", 2026, 3, bank, Paid, new[] { ("2210", 1700m), ("2230", 1984m), ("2240", 464m) }, "new"));
        Assert.Equal(HttpStatusCode.BadRequest, over.StatusCode);
        Assert.Contains("owed for Form 941 Q3 2026", await ErrorAsync(over));

        var salesTax = await host.PostResponseAsync("/api/payroll/taxes",
            await PaymentBodyAsync(host, "941", 2026, 3, bank, Paid, new[] { ("2260", 10m) }, "new"));
        Assert.Equal(HttpStatusCode.BadRequest, salesTax.StatusCode);
        Assert.Contains("Pick a payroll liability account", await ErrorAsync(salesTax));
        Assert.Equal(before, await EntryCountAsync(host));
    }

    [Fact]
    public async Task A_reversed_run_is_left_out_of_the_totals_and_the_ledger_match()
    {
        await using var host = await BooksAsync("s-corporation");
        await PostFixtureAsync(host, "s-corporation");
        var extra = await PostRunAsync(host, "s-corporation", "Employee B", new DateOnly(2026, 9, 30), 6000m, 600m, 372m, 87m);
        await host.PostAsync($"/api/ledger/entries/{extra.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = "2026-09-30", memo = "Entered twice" });

        var year = await YearAsync(host);

        Assert.Equal(8, year.GetProperty("runCount").GetInt32());
        Assert.Equal(24000m, Person(year, "Employee B").GetProperty("box1Wages").GetDecimal());
        Assert.Equal(16000m, Quarter(year, 3).GetProperty("wages").GetDecimal());
        Assert.True(Quarter(year, 3).GetProperty("matches").GetBoolean());
    }

    [Fact]
    public async Task A_reversed_payment_puts_the_amount_back_into_owed()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostFixtureAsync(host, "sole-proprietor");
        var bank = await AccountAsync(host, "1000");
        var saved = await host.PostAsync("/api/payroll/taxes",
            await PaymentBodyAsync(host, "941", 2026, 4, bank, Paid, new[] { ("2210", 1600m), ("2230", 1984m), ("2240", 464m) }, "new"));

        await host.PostAsync($"/api/ledger/entries/{saved.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = "2026-12-31", memo = "Wrong bank account" });

        var year = await YearAsync(host);
        Assert.Equal(4048m, Quarter(year, 4).GetProperty("owed941").GetDecimal());
        Assert.Equal(-6400m, await BalanceAsync(host, "2210"));
    }

    [Fact]
    public async Task A_locked_period_and_a_run_with_no_person_are_refused_and_leave_nothing_behind()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostFixtureAsync(host, "sole-proprietor");
        var march = (await host.GetAsync("/api/ledger/periods")).EnumerateArray()
            .Single(p => p.GetProperty("startDate").GetString()!.StartsWith("2026-03", StringComparison.Ordinal));
        await host.PostAsync($"/api/ledger/periods/{march.GetProperty("id").GetGuid()}/lock");
        var runsBefore = (await host.GetAsync("/api/payroll")).GetArrayLength();
        var entriesBefore = await EntryCountAsync(host);

        var locked = await host.PostResponseAsync("/api/payroll",
            await RunBodyAsync(host, "sole-proprietor", "Shareholder A", PayDates[0], 10000m, 1000m, 620m, 145m));
        Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);

        var noPerson = await host.PostResponseAsync("/api/payroll",
            await RunBodyAsync(host, "sole-proprietor", "", PayDates[1], 10000m, 1000m, 620m, 145m));
        Assert.Equal(HttpStatusCode.BadRequest, noPerson.StatusCode);
        Assert.Contains("Say who", await ErrorAsync(noPerson));

        Assert.Equal(runsBefore, (await host.GetAsync("/api/payroll")).GetArrayLength());
        Assert.Equal(entriesBefore, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Each_payroll_account_shows_what_is_owed_on_it_and_a_payment_lowers_it()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostFixtureAsync(host, "sole-proprietor");

        var before = await YearAsync(host);
        Assert.Equal(6400m, PayrollAccount(before, "2210").GetProperty("balance").GetDecimal());
        Assert.Equal(7936m, PayrollAccount(before, "2230").GetProperty("balance").GetDecimal());
        Assert.Equal(1856m, PayrollAccount(before, "2240").GetProperty("balance").GetDecimal());

        var bank = await AccountAsync(host, "1000");
        await host.PostAsync("/api/payroll/taxes",
            await PaymentBodyAsync(host, "941", 2026, 4, bank, Paid, new[] { ("2210", 1600m), ("2230", 1984m), ("2240", 464m) }, "new"));

        var after = await YearAsync(host);
        Assert.Equal(4800m, PayrollAccount(after, "2210").GetProperty("balance").GetDecimal());
    }

    private static JsonElement PayrollAccount(JsonElement year, string code)
        => year.GetProperty("payrollAccounts").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code);

    [Fact]
    public async Task A_confirmation_number_that_looks_like_a_card_is_previewed_the_way_it_is_saved()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostFixtureAsync(host, "sole-proprietor");
        var bank = await AccountAsync(host, "1000");

        var preview = await host.PostAsync("/api/payroll/taxes/preview",
            await PaymentBodyAsync(host, "941", 2026, 4, bank, Paid, new[] { ("2210", 1600m) }, "new", "4111111111111111"));

        Assert.DoesNotContain("4111111111111111", preview.GetRawText());
        Assert.Contains("[CARD ****1111", preview.GetRawText());
    }

    [Fact]
    public async Task The_confirmation_number_is_kept_in_the_entry_memo_and_a_long_one_is_refused_without_being_echoed()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostFixtureAsync(host, "sole-proprietor");
        var bank = await AccountAsync(host, "1000");
        var lines = new[] { ("2210", 1600m), ("2230", 1984m), ("2240", 464m) };

        var preview = await host.PostAsync("/api/payroll/taxes/preview",
            await PaymentBodyAsync(host, "941", 2026, 4, bank, Paid, lines, "new", "EFT-0042-QX"));
        var memos = preview.GetProperty("entry").GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("memo").GetString() ?? string.Empty).ToList();
        Assert.Equal(4, memos.Count);
        Assert.All(memos, memo => Assert.Contains("confirmation EFT-0042-QX", memo));

        var longNumber = new string('X', 41);
        var refused = await host.PostResponseAsync("/api/payroll/taxes",
            await PaymentBodyAsync(host, "941", 2026, 4, bank, Paid, lines, "new", longNumber));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var message = await ErrorAsync(refused);
        Assert.Contains("40 characters", message);
        Assert.DoesNotContain(longNumber, message);
    }

    [Fact]
    public async Task The_year_end_export_is_a_csv_of_the_totals_and_a_label_starting_with_equals_is_defused()
    {
        await using var host = await BooksAsync("sole-proprietor");
        await PostRunAsync(host, "sole-proprietor", "=SUM(A1)", new DateOnly(2026, 2, 27), 1000m, 100m, 62m, 14m);

        var response = await host.GetRawAsync("/api/payroll/export?year=2026");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("Form 941,Q1 deposit,252.00,252.00", csv);
        Assert.Contains("W-2,'=SUM(A1): box 1 wages,1000.00,", csv);
        Assert.DoesNotContain("\n=", csv);
    }

    /// <summary>The BG-376 fixture: two people. Each quarter wages are 16,000, Form 941 is 4,048, and Form 940 of 84 is in Q4.</summary>
    private static async Task PostFixtureAsync(TestHost host, string kind)
    {
        for (var i = 0; i < PayDates.Length; i++)
        {
            await PostRunAsync(host, kind, "Shareholder A", PayDates[i], 10000m, 1000m, 620m, 145m, i == 3 ? 84m : 0m);
            await PostRunAsync(host, kind, "Employee B", PayDates[i], 6000m, 600m, 372m, 87m);
        }
    }

    private static async Task<JsonElement> PostRunAsync(TestHost host, string kind, string person, DateOnly payDate,
        decimal gross, decimal fed, decimal ss, decimal med, decimal futa = 0m)
        => await host.PostAsync("/api/payroll", await RunBodyAsync(host, kind, person, payDate, gross, fed, ss, med, futa));

    /// <summary>One person's run: employee lines to 2210/2230/2240, the employer halves debited to the employer tax expense.</summary>
    private static async Task<object> RunBodyAsync(TestHost host, string kind, string person, DateOnly payDate,
        decimal gross, decimal fed, decimal ss, decimal med, decimal futa = 0m)
    {
        var sCorp = kind == "s-corporation";
        var wages = await AccountAsync(host, sCorp ? "5200" : "6410");
        var expense = await AccountAsync(host, sCorp ? "5630" : "6430");
        var lines = new List<object>
        {
            Line(await AccountAsync(host, "2210"), "Federal income tax", fed, "FederalIncome", "Employee", null),
            Line(await AccountAsync(host, "2230"), "Social Security", ss, "SocialSecurity", "Employee", null),
            Line(await AccountAsync(host, "2240"), "Medicare", med, "Medicare", "Employee", null),
            Line(await AccountAsync(host, "2230"), "Social Security employer share", ss, "SocialSecurity", "Employer", expense),
            Line(await AccountAsync(host, "2240"), "Medicare employer share", med, "Medicare", "Employer", expense)
        };
        if (futa > 0m)
            lines.Add(Line(await AccountAsync(host, "2250"), "Federal unemployment", futa, "FederalUnemployment", "Employer", expense));

        var quarterStart = new DateOnly(payDate.Year, (payDate.Month - 1) / 3 * 3 + 1, 1);
        return new
        {
            periodStart = quarterStart.ToString("yyyy-MM-dd"),
            periodEnd = payDate.ToString("yyyy-MM-dd"),
            payDate = payDate.ToString("yyyy-MM-dd"),
            personLabel = person,
            gross,
            net = gross - fed - ss - med,
            wageAccountId = wages,
            netAccountId = await AccountAsync(host, "1000"),
            withholdings = lines
        };
    }

    private static object Line(Guid account, string label, decimal amount, string type, string side, Guid? expense)
        => new { accountId = account, label, amount, taxType = type, side, expenseAccountId = expense };

    private static async Task<object> PaymentBodyAsync(TestHost host, string form, int year, int? quarter, Guid bank,
        DateOnly paid, (string Code, decimal Amount)[] lines, string mode, string? confirmation = null)
    {
        var resolved = new List<object>();
        foreach (var (code, amount) in lines)
            resolved.Add(new { accountId = await AccountAsync(host, code), amount });
        return new
        {
            datePaid = paid.ToString("yyyy-MM-dd"), form, year, quarter, paidFromAccountId = bank, lines = resolved,
            entry = new { mode, entryId = (Guid?)null }, confirmation
        };
    }

    private static async Task<JsonElement> YearAsync(TestHost host) => await host.GetAsync("/api/payroll/year?year=2026");

    // The year view masks names on the way out (Employee B reads as "Employee [NAME ...]"), so match on the first word.
    private static JsonElement Person(JsonElement year, string label)
        => year.GetProperty("people").EnumerateArray().Single(p => p.GetProperty("personLabel").GetString()!.StartsWith(label.Split(' ')[0], StringComparison.Ordinal));

    private static JsonElement Quarter(JsonElement year, int quarter)
        => year.GetProperty("quarters").EnumerateArray().Single(q => q.GetProperty("quarter").GetInt32() == quarter);

    private static async Task<Guid> AccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    /// <summary>The signed ledger balance: debits are positive, so a payable shows as negative.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    private static async Task<string> ErrorAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("error").GetString() ?? string.Empty;
    }
}
