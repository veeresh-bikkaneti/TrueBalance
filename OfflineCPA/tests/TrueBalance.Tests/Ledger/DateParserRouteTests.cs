using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-157 round 3, through the real HTTP host from fresh seeded books: the date a journal entry
/// carries must be accepted when it is ISO (yyyy-MM-dd) and refused with a visible error naming
/// the field when it is not; an opening balance keeps the sign the user typed; a journal line
/// carrying a negative amount must not post silently.
/// </summary>
public sealed class DateParserRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-date-parser", Guid.NewGuid().ToString("N"));

    public DateParserRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static async Task<JsonElement> AccountsAsync(TestHost host) => await host.GetAsync("/api/ledger/accounts");

    private static Guid ByCode(JsonElement accounts, string code)
        => accounts.EnumerateArray().First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static Guid ByType(JsonElement accounts, string type)
        => accounts.EnumerateArray().First(a => a.GetProperty("type").GetString() == type).GetProperty("accountId").GetGuid();

    [Fact]
    public async Task Iso_date_accepted_on_journal_entry_post()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var bank = ByCode(accounts, "1000");
        var revenue = ByType(accounts, "revenue");

        // The journal screen sends the date as an ISO string with no period id.
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "ISO date entry",
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = revenue, amount = -100.00m },
            },
        });
        var id = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{id}/post");

        // Not silently rejected and not misdated: the posted line lands on 2026-01-15.
        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        var row = register.GetProperty("rows").EnumerateArray()
            .Single(r => r.GetProperty("memo").GetString() == "ISO date entry");
        Assert.Equal("2026-01-15", row.GetProperty("date").GetString());
        Assert.Equal(100.00m, row.GetProperty("debit").GetDecimal());
    }

    [Fact]
    public async Task US_display_date_accepted_on_journal_entry_post()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var bank = ByCode(accounts, "1000");
        var revenue = ByType(accounts, "revenue");

        // BG-157 decision 2: every write path accepts M/d/yyyy as well as yyyy-MM-dd.
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "1/15/2026",
            memo = "US display date entry",
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = revenue, amount = -100.00m },
            },
        });
        var id = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{id}/post");

        // Not misdated: the posted line lands on 2026-01-15, the same day ISO would give.
        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        var row = register.GetProperty("rows").EnumerateArray()
            .Single(r => r.GetProperty("memo").GetString() == "US display date entry");
        Assert.Equal("2026-01-15", row.GetProperty("date").GetString());
        Assert.Equal(100.00m, row.GetProperty("debit").GetDecimal());
    }

    [Fact]
    public async Task Bad_date_names_the_field()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var bank = ByCode(accounts, "1000");
        var revenue = ByType(accounts, "revenue");

        var response = await host.PostResponseAsync("/api/ledger/entries", new
        {
            date = "not-a-date",
            memo = "Bad date entry",
            lines = new[]
            {
                new { accountId = bank, amount = 100.00m },
                new { accountId = revenue, amount = -100.00m },
            },
        });

        var status = (int)response.StatusCode;
        Assert.True(status is 400 or 422, $"Bad date answered HTTP {status}, expected 400 or 422.");
        var body = await TestHost.BodyAsync(response);
        Assert.True(
            body.Contains("date", StringComparison.OrdinalIgnoreCase),
            $"The refusal named no date field; the response body was [{body}].");
    }

    [Fact]
    public async Task Opening_balance_negative_keeps_its_sign()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var bank = ByCode(accounts, "1000");
        var equity = ByCode(accounts, "3000");

        // -25.00 on the asset means the opposite of its normal balance; the set must still
        // balance against the opening equity account.
        await host.PostAsync("/api/ledger/opening-balances", new
        {
            lines = new[]
            {
                new { accountId = bank, amount = -25.00m },
                new { accountId = equity, amount = 25.00m },
            },
        });

        // The live opening lines keep the sign the user typed — never flipped to +25.00.
        var current = await host.GetAsync("/api/ledger/opening-balances");
        var line = current.GetProperty("lines").EnumerateArray()
            .Single(l => l.GetProperty("accountId").GetGuid() == bank);
        Assert.Equal(-25.00m, line.GetProperty("amount").GetDecimal());

        // And the posted entry carries it: a 25.00 credit on the asset, balance -25.00.
        var register = await host.GetAsync($"/api/ledger/accounts/{bank}/register");
        var row = register.GetProperty("rows").EnumerateArray()
            .Single(r => r.GetProperty("reference").GetString() == "OB");
        Assert.Equal(25.00m, row.GetProperty("credit").GetDecimal());
        Assert.Equal(-25.00m, row.GetProperty("balance").GetDecimal());
    }

    private static async Task<(TestHost Host, Guid Bank, Guid Expense)> LinesHostAsync(string root)
    {
        var host = await TestHost.OpenAsync(root);
        var accounts = await AccountsAsync(host);
        return (host, ByCode(accounts, "1000"), ByType(accounts, "expense"));
    }

    private static Task<HttpResponseMessage> DraftAsync(TestHost host, params object[] lines)
        => host.PostResponseAsync("/api/ledger/entries", new { date = "2026-01-15", memo = "Line shape entry", lines });

    private static async Task AssertRefusedAsync(TestHost host, HttpResponseMessage draft, Guid expense, string message)
    {
        var body = await TestHost.BodyAsync(draft);
        Assert.False(draft.IsSuccessStatusCode, $"The draft was accepted: [{(int)draft.StatusCode} {body}]");
        Assert.Contains(message, body, StringComparison.Ordinal);
        var register = await host.GetAsync($"/api/ledger/accounts/{expense}/register");
        Assert.Empty(register.GetProperty("rows").EnumerateArray());
    }

    private const string NegativeMessage = "Use the other column instead of a negative amount.";

    [Fact]
    public async Task Negative_journal_line_refused()
    {
        var (host, bank, expense) = await LinesHostAsync(_root);
        await using var _ = host;

        var draft = await DraftAsync(host,
            new { accountId = expense, debit = -25.00m, credit = 0m },
            new { accountId = bank, debit = 0m, credit = -25.00m });

        await AssertRefusedAsync(host, draft, expense, NegativeMessage);
    }

    [Fact]
    public async Task Negative_credit_line_refused()
    {
        var (host, bank, expense) = await LinesHostAsync(_root);
        await using var _ = host;

        var draft = await DraftAsync(host,
            new { accountId = expense, debit = 25.00m },
            new { accountId = bank, credit = -25.00m });

        await AssertRefusedAsync(host, draft, expense, NegativeMessage);
    }

    [Theory]
    [InlineData(25, 10, null, "not both")]
    [InlineData(0, 0, null, "not both")]
    [InlineData(25, 0, -25, "does not match")]
    public async Task Bad_debit_credit_pair_refused(int debit, int credit, int? amount, string message)
    {
        var (host, bank, expense) = await LinesHostAsync(_root);
        await using var _ = host;

        var draft = await DraftAsync(host,
            new { accountId = expense, debit = (decimal)debit, credit = (decimal)credit, amount = (decimal?)amount },
            new { accountId = bank, amount = -25.00m });

        await AssertRefusedAsync(host, draft, expense, message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Debit_credit_and_amount_only_lines_both_post(bool columns)
    {
        var (host, bank, expense) = await LinesHostAsync(_root);
        await using var _ = host;

        var draft = columns
            ? await DraftAsync(host, new { accountId = expense, debit = 25.00m }, new { accountId = bank, debit = 0m, credit = 25.00m })
            : await DraftAsync(host, new { accountId = expense, amount = 25.00m }, new { accountId = bank, amount = -25.00m });
        var body = await TestHost.BodyAsync(draft);
        Assert.True(draft.IsSuccessStatusCode, body);
        await host.PostAsync($"/api/ledger/entries/{JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid()}/post");

        var register = await host.GetAsync($"/api/ledger/accounts/{expense}/register");
        var row = Assert.Single(register.GetProperty("rows").EnumerateArray());
        Assert.Equal(25.00m, row.GetProperty("debit").GetDecimal());
    }
}
