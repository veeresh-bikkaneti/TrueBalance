using System.Net;
using System.Text.Json;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-379: splitting a net card processor deposit into gross sales, processor fee and sales tax, through the real HTTP host
/// and EF store, on fresh sole proprietor books. Covers a pending bank line, a new entry, a posted-row reclass, zero parts left
/// out, the parts refusal with the screen's wording, and the lock.
/// </summary>
public sealed class CardPayoutRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 18);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-card-payout", Guid.NewGuid().ToString("N"));

    public CardPayoutRouteTests() => Directory.CreateDirectory(_root);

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

    /// <summary>The raw signed balance from the ledger. Debits are positive, so a credit such as sales shows as negative.</summary>
    /// <summary>An account with no postings is not listed, so it reads as zero.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    /// <summary>Posts a plain entry, the way an earlier sale or a filed bank line looks, then posts it.</summary>
    private static async Task<Guid> HandPostAsync(TestHost host, params (Guid Account, decimal Amount)[] lines)
    {
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = Day.ToString("yyyy-MM-dd"), memo = "Hand entry",
            lines = lines.Select(l => new { accountId = l.Account, amount = l.Amount }).ToArray(),
        });
        var id = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{id}/post");
        return id;
    }

    /// <summary>A bank line waiting to be posted, imported the way the statement screen does it.</summary>
    private static async Task<Guid> ImportRowAsync(TestHost host, Guid bank, decimal amount, string description)
    {
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},{description},{amount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
    }

    private static object Split(Guid bank, Guid sales, decimal bankAmount, decimal gross, decimal fee, decimal tax, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), bankAmount, grossSales = gross, processorFee = fee, salesTax = tax,
        salesAccountId = sales, bankAccountId = bank, entry,
    };

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    [Fact]
    public async Task Fresh_books_list_no_payouts_and_name_the_sole_proprietor_fee_account()
    {
        await using var host = await OpenAsync();

        var overview = await host.GetAsync("/api/guided/card-payouts");

        Assert.Equal(0, overview.GetProperty("payouts").GetArrayLength());
        Assert.Equal("6300", overview.GetProperty("feeAccountCode").GetString());
        Assert.Contains(overview.GetProperty("salesAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "4000");
        Assert.Contains(overview.GetProperty("bankAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "1000");
    }

    [Fact]
    public async Task A_pending_bank_line_splits_into_sales_tax_and_fee_and_the_line_is_posted_to_sales()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var row = await ImportRowAsync(host, bank, 1842.15m, "CARD PROCESSOR PAYOUT");
        var before = await EntryCountAsync(host);

        var saved = await host.PostAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("existing", row)));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(before + 1, await EntryCountAsync(host));
        Assert.Equal(1842.15m, await BalanceAsync(host, "1000"));
        Assert.Equal(-1800m, await BalanceAsync(host, "4000"));
        Assert.Equal(-108m, await BalanceAsync(host, "2260"));
        Assert.Equal(65.85m, await BalanceAsync(host, "6300"));
        var stored = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.Id == row));
        Assert.Equal(StagedRowStatus.Posted, stored.Status);
        Assert.Equal((Guid?)sales, stored.CategoryAccountId);
        Assert.Equal(saved.GetProperty("entryId").GetGuid(), stored.JournalEntryId);
    }

    [Fact]
    public async Task A_new_entry_on_fresh_books_posts_the_whole_split_without_a_bank_line()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");

        var saved = await host.PostAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("new")));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(1842.15m, await BalanceAsync(host, "1000"));
        Assert.Equal(-1800m, await BalanceAsync(host, "4000"));
        Assert.Equal(-108m, await BalanceAsync(host, "2260"));
        Assert.Equal(65.85m, await BalanceAsync(host, "6300"));
    }

    [Fact]
    public async Task A_posted_bank_line_filed_whole_to_sales_is_reclassed_to_the_split_and_the_bank_does_not_move()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var filed = await HandPostAsync(host, (bank, 1842.15m), (sales, -1842.15m));
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("existing", filed)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before + 1, await EntryCountAsync(host));
        Assert.Equal(1842.15m, await BalanceAsync(host, "1000"));
        Assert.Equal(-1800m, await BalanceAsync(host, "4000"));
        Assert.Equal(-108m, await BalanceAsync(host, "2260"));
        Assert.Equal(65.85m, await BalanceAsync(host, "6300"));
    }

    [Fact]
    public async Task A_preview_shows_four_balanced_lines_with_the_parts_total_and_saves_nothing()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var before = await EntryCountAsync(host);

        var preview = await host.PostAsync("/api/guided/card-payouts/preview",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("new")));

        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(4, preview.GetProperty("entry").GetProperty("lines").GetArrayLength());
        Assert.Equal(1842.15m, preview.GetProperty("parts").GetDecimal());
        Assert.Equal(before, await EntryCountAsync(host));
    }

    [Fact]
    public async Task Zero_fee_and_zero_tax_are_left_out_of_the_entry()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");

        var preview = await host.PostAsync("/api/guided/card-payouts/preview",
            Split(bank, sales, 1800m, 1800m, 0m, 0m, Mode("new")));

        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(2, preview.GetProperty("entry").GetProperty("lines").GetArrayLength());
    }

    [Fact]
    public async Task Parts_that_do_not_add_up_to_the_bank_line_are_refused_on_preview_and_on_save()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var row = await ImportRowAsync(host, bank, 1842.15m, "CARD PROCESSOR PAYOUT");
        var before = await EntryCountAsync(host);
        const string Wording = "The parts add up to $1,844.30, but the bank line is $1,842.15. They are $2.15 apart.";

        var preview = await host.PostResponseAsync("/api/guided/card-payouts/preview",
            Split(bank, sales, 1842.15m, 1800m, 63.70m, 108m, Mode("existing", row)));
        var save = await host.PostResponseAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 63.70m, 108m, Mode("existing", row)));

        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, save.StatusCode);
        using (var body = JsonDocument.Parse(await save.Content.ReadAsStringAsync()))
            Assert.Equal(Wording, body.RootElement.GetProperty("error").GetString());
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task A_locked_period_refuses_the_split_and_leaves_the_bank_line_pending()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var row = await ImportRowAsync(host, bank, 1842.15m, "CARD PROCESSOR PAYOUT");
        // A period appears once something is posted in it, as on the sales tax lock test.
        await HandPostAsync(host, (bank, 100m), (sales, -100m));
        var period = (await host.GetAsync("/api/ledger/periods")).EnumerateArray()
            .Single(p => p.GetProperty("startDate").GetString()!.StartsWith("2026-12", StringComparison.Ordinal));
        await host.PostAsync($"/api/ledger/periods/{period.GetProperty("id").GetGuid()}/lock");
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("existing", row)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(-100m, await BalanceAsync(host, "4000")); // only the setup posting; the split did not post
        Assert.Equal(0m, await BalanceAsync(host, "6300"));
        var stored = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.Id == row));
        Assert.Equal(StagedRowStatus.Pending, stored.Status);
        using (var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            Assert.DoesNotContain("payment", body.RootElement.GetProperty("error").GetString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_split_row_leaves_the_payout_list_and_a_reversed_split_brings_it_back()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var row = await ImportRowAsync(host, bank, 1842.15m, "CARD PROCESSOR PAYOUT");
        var saved = await host.PostAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("existing", row)));

        var afterSplit = await host.GetAsync("/api/guided/card-payouts");
        Assert.Equal(0, afterSplit.GetProperty("payouts").GetArrayLength());

        await host.PostAsync($"/api/ledger/entries/{saved.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Split entered in error" });

        var afterReverse = await host.GetAsync("/api/guided/card-payouts");
        var payout = Assert.Single(afterReverse.GetProperty("payouts").EnumerateArray());
        Assert.Equal(row, payout.GetProperty("rowId").GetGuid());
    }

    [Fact]
    public async Task A_split_row_whose_entry_was_reversed_can_be_split_again()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var row = await ImportRowAsync(host, bank, 1842.15m, "CARD PROCESSOR PAYOUT");
        var first = await host.PostAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("existing", row)));
        await host.PostAsync($"/api/ledger/entries/{first.GetProperty("entryId").GetGuid()}/reverse",
            new { reversalDate = Day.ToString("yyyy-MM-dd"), memo = "Split entered in error" });

        var again = await host.PostAsync("/api/guided/card-payouts",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("existing", row)));

        Assert.NotEqual(first.GetProperty("entryId").GetGuid(), again.GetProperty("entryId").GetGuid());
        Assert.Equal(1842.15m, await BalanceAsync(host, "1000"));
        Assert.Equal(-1800m, await BalanceAsync(host, "4000"));
        Assert.Equal(-108m, await BalanceAsync(host, "2260"));
        Assert.Equal(65.85m, await BalanceAsync(host, "6300"));
        var afterResplit = await host.GetAsync("/api/guided/card-payouts");
        Assert.Equal(0, afterResplit.GetProperty("payouts").GetArrayLength());
    }

    [Fact]
    public async Task S_corporation_books_offer_6200_for_the_processor_fee_and_never_6300()
    {
        await using var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind = "s-corporation" });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");

        var overview = await host.GetAsync("/api/guided/card-payouts");
        var preview = await host.PostAsync("/api/guided/card-payouts/preview",
            Split(bank, sales, 1842.15m, 1800m, 65.85m, 108m, Mode("new")));

        Assert.Equal("6200", overview.GetProperty("feeAccountCode").GetString());
        Assert.Equal("Other Deductions", overview.GetProperty("feeAccountName").GetString());
        var codes = preview.GetProperty("entry").GetProperty("lines").EnumerateArray()
            .Select(l => l.GetProperty("code").GetString()).ToList();
        Assert.Contains("6200", codes);
        Assert.DoesNotContain("6300", codes);
    }
}
