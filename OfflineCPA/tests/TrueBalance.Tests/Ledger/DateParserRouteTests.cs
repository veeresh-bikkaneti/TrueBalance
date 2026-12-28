using System.Net;
using System.Text.Json;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-157 round 3, through the real HTTP host from fresh seeded books: the date a journal entry
/// carries must be accepted when it is ISO (yyyy-MM-dd) and refused with a visible error naming
/// the field when it is not; an opening balance keeps the sign the user typed; a journal line
/// with a minus typed in Debit or Credit is refused.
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

    // The journal screen sends the two columns as typed, so a minus in either one is refused here.
    [Fact]
    public async Task Negative_journal_line_refused()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var bank = ByCode(accounts, "1000");
        var expense = ByType(accounts, "expense");

        // A negative typed into the Debit column. As a signed amount this entry would balance,
        // so only the minus sign is in question.
        var draft = await host.PostResponseAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Negative debit line",
            lines = new[]
            {
                new { accountId = expense, debit = -25.00m, credit = 0m },
                new { accountId = bank, debit = 25.00m, credit = 0m },
            },
        });
        var draftBody = await TestHost.BodyAsync(draft);
        var posted = draft.IsSuccessStatusCode
            ? await host.PostResponseAsync($"/api/ledger/entries/{JsonDocument.Parse(draftBody).RootElement.GetProperty("id").GetGuid()}/post")
            : draft;

        Assert.False(posted.IsSuccessStatusCode,
            "A journal entry with a negative amount on a debit line posted without any refusal. " +
            $"Draft: [{(int)draft.StatusCode} {draftBody}] Post: [{(int)posted.StatusCode} {await TestHost.BodyAsync(posted)}]");
        var error = await TestHost.BodyAsync(posted);
        Assert.False(string.IsNullOrWhiteSpace(error), "The refusal carried no visible error message.");
        Assert.Contains("Use the other column instead of a negative amount.", error);

        // Nothing may land in the register.
        var register = await host.GetAsync($"/api/ledger/accounts/{expense}/register");
        Assert.DoesNotContain(register.GetProperty("rows").EnumerateArray(),
            r => r.GetProperty("memo").GetString() == "Negative debit line");
    }

    [Theory]
    [InlineData("""{"credit":-25}""", "Use the other column instead of a negative amount.")]
    [InlineData("""{"debit":-25,"credit":-50}""", "Use the other column instead of a negative amount.")]
    [InlineData("""{"debit":25,"credit":25}""", "Enter either a debit or a credit on a line, not both.")]
    [InlineData("""{"debit":0,"credit":0}""", "Enter a debit or a credit on each line.")]
    [InlineData("""{"amount":-25,"debit":25}""", "The amount does not match the debit and credit.")]
    public async Task Debit_and_credit_must_be_one_positive_figure(string columns, string message)
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var line = System.Text.Json.Nodes.JsonNode.Parse(columns)!.AsObject();
        line["accountId"] = ByType(accounts, "expense");

        var draft = await host.PostResponseAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Bad columns",
            lines = new object[] { line, new { accountId = ByCode(accounts, "1000"), amount = 25.00m } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, draft.StatusCode);
        Assert.Contains(message, await TestHost.BodyAsync(draft));
    }

    [Fact]
    public async Task Debit_and_credit_columns_post_to_the_matching_side()
    {
        await using var host = await TestHost.OpenAsync(_root);
        var accounts = await AccountsAsync(host);
        var bank = ByCode(accounts, "1000");
        var expense = ByType(accounts, "expense");

        // One column may be left out, and an amount that agrees may ride along.
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = "2026-01-15",
            memo = "Two columns",
            lines = new object[]
            {
                new { accountId = expense, debit = 25.00m },
                new { accountId = bank, debit = 0m, credit = 25.00m, amount = -25.00m },
            },
        });
        await host.PostAsync($"/api/ledger/entries/{draft.GetProperty("id").GetGuid()}/post");

        var debited = (await host.GetAsync($"/api/ledger/accounts/{expense}/register")).GetProperty("rows").EnumerateArray().Single();
        var credited = (await host.GetAsync($"/api/ledger/accounts/{bank}/register")).GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(25.00m, debited.GetProperty("debit").GetDecimal());
        Assert.Equal(25.00m, credited.GetProperty("credit").GetDecimal());
    }
}
