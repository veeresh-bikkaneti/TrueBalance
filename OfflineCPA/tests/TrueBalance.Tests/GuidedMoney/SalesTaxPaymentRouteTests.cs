using System.Net;
using System.Text.Json;
using Application.GuidedMoney;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-377: paying collected sales tax, through the real HTTP host and EF store, on fresh sole proprietor books. Covers the
/// new, pending and already-posted bank rows, a late fee, the over-owed refusal, the lock, and the shared poster on a split.
/// </summary>
public sealed class SalesTaxPaymentRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 20);
    private const string Period = "Oct to Dec 2026";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-sales-tax", Guid.NewGuid().ToString("N"));

    public SalesTaxPaymentRouteTests() => Directory.CreateDirectory(_root);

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

    private static async Task<Guid> ExpenseAsync(TestHost host)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("type").GetString()!.Equals("expense", StringComparison.OrdinalIgnoreCase)
                && a.GetProperty("isActive").GetBoolean()).GetProperty("accountId").GetGuid();

    /// <summary>The raw signed balance from the ledger. Debits are positive, so a payable shows as negative.</summary>
    /// <summary>An account with no postings is not listed, so it reads as zero.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    /// <summary>Posts a plain entry, such as the sales that collected the tax, then posts it.</summary>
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

    /// <summary>Collects $1,236.40 of sales tax: Dr bank, Cr 2260, the way a sale records it.</summary>
    private static async Task CollectTaxAsync(TestHost host, Guid bank, decimal amount = 1236.40m)
    {
        var tax = await AccountAsync(host, "2260");
        await HandPostAsync(host, (bank, amount), (tax, -amount));
    }

    private static object Pay(Guid bank, decimal amount, object entry, decimal lateFee = 0m, Guid? fee = null) => new
    {
        datePaid = Day.ToString("yyyy-MM-dd"), period = Period, paidTo = "Example State", amount, lateFee,
        feeAccountId = fee, paidFromAccountId = bank, entry,
    };

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    /// <summary>A bank line waiting to be posted, imported the way the statement screen does it.</summary>
    private static async Task<Guid> ImportRowAsync(TestHost host, Guid bank, decimal amount)
    {
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},STATE SALES TAX,{amount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Fresh_books_show_what_is_owed_and_the_accounts_to_pick()
    {
        await using var host = await OpenAsync();

        var overview = await host.GetAsync("/api/guided/sales-tax");

        Assert.Equal(0m, overview.GetProperty("owed").GetDecimal());
        Assert.Contains(overview.GetProperty("bankAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "1000");
        Assert.NotEmpty(overview.GetProperty("expenseAccounts").EnumerateArray());
    }

    [Fact]
    public async Task A_new_entry_lowers_the_tax_payable_and_adds_no_expense()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var expense = await ExpenseAsync(host);
        var expenseBefore = await BalanceAsync(host, (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("accountId").GetGuid() == expense).GetProperty("code").GetString()!);

        var saved = await host.PostAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("new")));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(0m, await BalanceAsync(host, "2260"));
        Assert.Equal(expenseBefore, await BalanceAsync(host, (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("accountId").GetGuid() == expense).GetProperty("code").GetString()!));
    }

    [Fact]
    public async Task A_preview_shows_the_lines_and_saves_nothing()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var before = await EntryCountAsync(host);

        var preview = await host.PostAsync("/api/guided/sales-tax/preview", Pay(bank, 1236.40m, Mode("new")));

        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(before, await EntryCountAsync(host));
    }

    [Fact]
    public async Task More_than_the_amount_owed_is_refused_and_nothing_posts()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/sales-tax", Pay(bank, 1500m, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains("$1,236.40 you owe", body.RootElement.GetProperty("error").GetString());
        Assert.Equal(before, await EntryCountAsync(host));
    }

    [Fact]
    public async Task A_pending_bank_line_is_posted_once_with_the_same_entry_and_marked_posted()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var row = await ImportRowAsync(host, bank, -1236.40m);

        var saved = await host.PostAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("existing", row)));

        Assert.Equal(0m, await BalanceAsync(host, "2260"));
        var stored = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.Id == row));
        Assert.Equal(StagedRowStatus.Posted, stored.Status);
        Assert.Equal(saved.GetProperty("entryId").GetGuid(), stored.JournalEntryId);

        var again = await host.PostResponseAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("existing", row)));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task A_new_entry_is_refused_while_a_pending_bank_line_already_holds_this_money()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var row = await ImportRowAsync(host, bank, -1236.40m);

        var response = await host.PostResponseAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("possible_duplicate", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(row, body.RootElement.GetProperty("matchedLineId").GetGuid());
    }

    [Fact]
    public async Task A_posted_bank_line_filed_to_an_expense_is_reclassed_to_2260_and_the_expense_nets_to_zero()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var expense = await ExpenseAsync(host);
        var expenseCode = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("accountId").GetGuid() == expense).GetProperty("code").GetString()!;
        await CollectTaxAsync(host, bank);
        var filed = await HandPostAsync(host, (bank, -1236.40m), (expense, 1236.40m));
        var before = await EntryCountAsync(host);

        await host.PostAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("existing", filed)));

        Assert.Equal(0m, await BalanceAsync(host, "2260"));
        Assert.Equal(0m, await BalanceAsync(host, expenseCode));
        Assert.Equal(before + 1, await EntryCountAsync(host));
    }

    [Fact]
    public async Task A_posted_bank_line_already_on_sales_tax_links_without_a_second_entry()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var tax = await AccountAsync(host, "2260");
        await CollectTaxAsync(host, bank);
        var paid = await HandPostAsync(host, (bank, -1236.40m), (tax, 1236.40m));
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("existing", paid)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "2260"));
    }

    [Fact]
    public async Task A_late_fee_posts_to_the_chosen_expense_and_the_tax_part_still_clears_2260()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var fee = await ExpenseAsync(host);
        var feeCode = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("accountId").GetGuid() == fee).GetProperty("code").GetString()!;
        var feeBefore = await BalanceAsync(host, feeCode);

        await host.PostAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("new"), lateFee: 25m, fee: fee));

        Assert.Equal(0m, await BalanceAsync(host, "2260"));
        Assert.Equal(feeBefore + 25m, await BalanceAsync(host, feeCode));
    }

    [Fact]
    public async Task A_locked_period_refuses_the_save_and_leaves_books_as_they_were()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await CollectTaxAsync(host, bank);
        var row = await ImportRowAsync(host, bank, -1236.40m);
        var period = (await host.GetAsync("/api/ledger/periods")).EnumerateArray()
            .Single(p => p.GetProperty("startDate").GetString()!.StartsWith("2026-12", StringComparison.Ordinal));
        await host.PostAsync($"/api/ledger/periods/{period.GetProperty("id").GetGuid()}/lock");
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/sales-tax", Pay(bank, 1236.40m, Mode("existing", row)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(1236.40m * -1, await BalanceAsync(host, "2260"));
        var stored = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.Id == row));
        Assert.Equal(StagedRowStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task A_card_payout_shaped_split_posts_through_the_shared_poster_and_balances()
    {
        // BG-379's shape, used here only to prove the shared poster takes N mixed-sign lines without changes.
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var tax = await AccountAsync(host, "2260");
        var fee = await ExpenseAsync(host);
        var bankBefore = await BalanceAsync(host, "1000");

        await host.WithServicesAsync(async s =>
        {
            var evt = new MoneyEvent("test-card-payout", Guid.NewGuid(), Day, bank, 1842.15m,
                new[] { new EventLine(sales, -1800m), new EventLine(fee, 65.85m), new EventLine(tax, -108m) },
                "Card processor payout", new EntryChoice("new"), "deposit", sales);
            return await s.GetRequiredService<MoneyEventPosting>().RecordAsync(evt);
        });

        Assert.Equal(bankBefore + 1842.15m, await BalanceAsync(host, "1000"));
        Assert.Equal(-108m, await BalanceAsync(host, "2260"));
    }

    [Fact]
    public async Task A_card_payout_whose_first_line_is_the_fee_marks_the_pending_bank_line_with_the_sales_account()
    {
        // The fee comes first, the sales line second, the sales tax third. The pending bank row must still end up
        // filed under the sales account, not under whichever line happens to be first.
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var tax = await AccountAsync(host, "2260");
        var fee = await ExpenseAsync(host);
        var row = await ImportRowAsync(host, bank, 1842.15m);

        await host.WithServicesAsync(async s =>
        {
            var evt = new MoneyEvent("test-card-payout", Guid.NewGuid(), Day, bank, 1842.15m,
                new[] { new EventLine(fee, 65.85m), new EventLine(sales, -1800m), new EventLine(tax, -108m) },
                "Card processor payout", new EntryChoice("existing", row), "deposit", sales);
            return await s.GetRequiredService<MoneyEventPosting>().RecordAsync(evt);
        });

        var stored = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.Id == row));
        Assert.Equal(StagedRowStatus.Posted, stored.Status);
        Assert.Equal((Guid?)sales, stored.CategoryAccountId);
    }
}
