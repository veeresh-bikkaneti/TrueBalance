using System.Net;
using System.Text.Json;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-380: card interest is its own charge, Dr interest expense and Cr card. Through the real HTTP host and EF store on fresh
/// sole proprietor books. The duplicate guard is checked three ways: a charge posted through a normal statement import, one
/// posted through this flow, and a reversed one that must not block.
/// </summary>
public sealed class CardInterestRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 18);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-card-interest", Guid.NewGuid().ToString("N"));

    public CardInterestRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<TestHost> OpenAsync()
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind = "sole-proprietor" });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    private static async Task<Guid> AccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    /// <summary>The raw signed balance from the ledger. Debits are positive. An account with no postings reads as zero.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    /// <summary>A bank line waiting to be posted, imported the way the statement screen does it.</summary>
    private static async Task<Guid> ImportRowAsync(TestHost host, Guid account, decimal amount, string description)
    {
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},{description},{amount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, account);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
    }

    private static object Charge(Guid card, decimal amount, object entry) => new
    {
        statementDate = Day.ToString("yyyy-MM-dd"), amount, cardAccountId = card, entry,
    };

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    [Fact]
    public async Task Fresh_books_post_the_card_interest_as_an_expense_and_a_credit_to_the_card()
    {
        await using var host = await OpenAsync();
        var card = await AccountAsync(host, "2300");
        var body = Charge(card, 12.34m, Mode("new"));

        var overview = await host.GetAsync("/api/guided/card-interest");
        Assert.Equal("6350", overview.GetProperty("interestAccountCode").GetString());
        Assert.Contains(overview.GetProperty("cardAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "2300");

        var preview = await host.PostAsync("/api/guided/card-interest/preview", body);
        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(2, preview.GetProperty("entry").GetProperty("lines").GetArrayLength());

        var before = await EntryCountAsync(host);
        var saved = await host.PostAsync("/api/guided/card-interest", body);

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(before + 1, await EntryCountAsync(host));
        Assert.Equal(12.34m, await BalanceAsync(host, "6350"));
        Assert.Equal(-12.34m, await BalanceAsync(host, "2300"));
    }

    [Fact]
    public async Task An_interest_charge_posted_through_a_normal_statement_import_blocks_the_flow_for_that_card_and_date()
    {
        await using var host = await OpenAsync();
        var card = await AccountAsync(host, "2300");
        var interest = await AccountAsync(host, "6350");
        var row = await ImportRowAsync(host, card, -12.34m, "CARD INTEREST CHARGE");
        await host.PostAsync($"/api/imports/rows/{row}/post", new { categoryAccountId = interest });
        Assert.Equal(12.34m, await BalanceAsync(host, "6350"));
        var before = await EntryCountAsync(host);

        var preview = await host.PostResponseAsync("/api/guided/card-interest/preview", Charge(card, 12.34m, Mode("new")));
        var save = await host.PostResponseAsync("/api/guided/card-interest", Charge(card, 12.34m, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, save.StatusCode);
        using (var body = JsonDocument.Parse(await save.Content.ReadAsStringAsync()))
            Assert.Contains("interest charge", body.RootElement.GetProperty("error").GetString());
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(12.34m, await BalanceAsync(host, "6350"));
    }

    [Fact]
    public async Task An_interest_charge_posted_through_this_flow_blocks_a_second_one_for_the_same_card_and_date()
    {
        await using var host = await OpenAsync();
        var card = await AccountAsync(host, "2300");
        var body = Charge(card, 12.34m, Mode("new"));
        await host.PostAsync("/api/guided/card-interest", body);
        var before = await EntryCountAsync(host);

        var second = await host.PostResponseAsync("/api/guided/card-interest", body);

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        using (var response = JsonDocument.Parse(await second.Content.ReadAsStringAsync()))
            Assert.Contains("interest charge", response.RootElement.GetProperty("error").GetString());
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(12.34m, await BalanceAsync(host, "6350"));
    }

    [Fact]
    public async Task A_reversed_interest_charge_does_not_block_a_new_one_for_the_same_card_and_date()
    {
        await using var host = await OpenAsync();
        var card = await AccountAsync(host, "2300");
        var body = Charge(card, 12.34m, Mode("new"));
        var first = await host.PostAsync("/api/guided/card-interest", body);
        await host.PostAsync($"/api/ledger/entries/{first.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Charge entered in error" });

        var again = await host.PostResponseAsync("/api/guided/card-interest", body);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(12.34m, await BalanceAsync(host, "6350"));
        Assert.Equal(-12.34m, await BalanceAsync(host, "2300"));
    }
}
