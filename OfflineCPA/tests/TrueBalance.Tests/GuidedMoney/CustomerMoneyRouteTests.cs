using System.Net;
using System.Text.Json;
using Application.GuidedMoney;
using Application.Ledger;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-378: bounced payments, through the real HTTP host and EF store, on fresh sole proprietor books. Each case checks that
/// income is never overstated, that the bank line is posted once, and that a refusal posts nothing.
/// </summary>
public sealed class CustomerMoneyRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 20);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-customer-money", Guid.NewGuid().ToString("N"));

    public CustomerMoneyRouteTests() => Directory.CreateDirectory(_root);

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

    /// <summary>The raw signed balance from the ledger. Debits are positive, so a receivable shows as positive and income as negative.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    /// <summary>Posts a plain entry, such as the receipt the customer paid, then posts it.</summary>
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
    private static async Task<Guid> ImportRowAsync(TestHost host, Guid bank, decimal amount)
    {
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},RETURNED ITEM,{amount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        return (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
    }

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    private static object Bounce(Guid bank, decimal amount, decimal fee, Guid? feeAccount, Guid? salesAccount, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), customer = "Customer C", amount, bankFee = fee,
        salesAccountId = salesAccount, feeAccountId = feeAccount, bankAccountId = bank, entry,
    };

    [Fact]
    public async Task Fresh_books_list_the_bank_income_and_expense_accounts_to_pick()
    {
        await using var host = await OpenAsync();

        var overview = await host.GetAsync("/api/guided/customer-money");

        Assert.Contains(overview.GetProperty("bankAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "1000");
        Assert.Contains(overview.GetProperty("incomeAccounts").EnumerateArray(), a => a.GetProperty("code").GetString() == "4000");
        Assert.NotEmpty(overview.GetProperty("expenseAccounts").EnumerateArray());
    }

    [Fact]
    public async Task A_bounced_invoice_payment_owes_the_invoice_again_and_adds_no_income()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await host.WithServicesAsync(s => s.GetRequiredService<AccountOnFirstUse>()
            .EnsureAsync(CustomerMoneyRules.ReceivableCode, CustomerMoneyRules.ReceivableName, AccountType.Asset));
        var receivable = await AccountAsync(host, "1100");
        var sales = await AccountAsync(host, "4000");
        var expense = await AccountAsync(host, "6200");
        await HandPostAsync(host, (receivable, 500m), (sales, -500m));   // the invoice, booked as income when it was sent
        await HandPostAsync(host, (bank, 500m), (receivable, -500m));    // the customer's payment against that invoice
        var incomeBefore = await BalanceAsync(host, "4000");

        var saved = await host.PostAsync("/api/guided/customer-money/bounced-payment",
            Bounce(bank, 500m, 15m, expense, null, Mode("new")));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(500m, await BalanceAsync(host, "1100"));
        Assert.Equal(-15m, await BalanceAsync(host, "1000"));
        Assert.Equal(incomeBefore, await BalanceAsync(host, "4000"));
    }

    [Fact]
    public async Task A_bounced_sale_is_taken_back_out_of_income_so_income_is_not_overstated()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var expense = await AccountAsync(host, "6200");
        await HandPostAsync(host, (bank, 500m), (sales, -500m));
        Assert.Equal(-500m, await BalanceAsync(host, "4000"));

        await host.PostAsync("/api/guided/customer-money/bounced-payment",
            Bounce(bank, 500m, 15m, expense, sales, Mode("new")));

        Assert.Equal(0m, await BalanceAsync(host, "4000"));
        Assert.Equal(-15m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task A_preview_shows_the_lines_and_saves_nothing()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var expense = await AccountAsync(host, "6200");
        await HandPostAsync(host, (bank, 500m), (sales, -500m));
        var before = await EntryCountAsync(host);

        var preview = await host.PostAsync("/api/guided/customer-money/bounced-payment/preview",
            Bounce(bank, 500m, 15m, expense, sales, Mode("new")));

        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(before, await EntryCountAsync(host));
    }

    [Fact]
    public async Task A_fee_without_an_expense_account_is_refused_and_nothing_posts()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        await HandPostAsync(host, (bank, 500m), (sales, -500m));
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/customer-money/bounced-payment",
            Bounce(bank, 500m, 15m, null, sales, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(-500m, await BalanceAsync(host, "4000"));
    }

    [Fact]
    public async Task A_bounced_bank_line_already_imported_is_posted_once_with_the_same_entry()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var expense = await AccountAsync(host, "6200");
        await HandPostAsync(host, (bank, 500m), (sales, -500m));
        var row = await ImportRowAsync(host, bank, -515m);

        var saved = await host.PostAsync("/api/guided/customer-money/bounced-payment",
            Bounce(bank, 500m, 15m, expense, sales, Mode("existing", row)));

        Assert.Equal(-15m, await BalanceAsync(host, "1000"));
        var stored = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .SingleAsync(r => r.Id == row));
        Assert.Equal(StagedRowStatus.Posted, stored.Status);
        Assert.Equal(saved.GetProperty("entryId").GetGuid(), stored.JournalEntryId);

        var again = await host.PostResponseAsync("/api/guided/customer-money/bounced-payment",
            Bounce(bank, 500m, 15m, expense, sales, Mode("existing", row)));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    private static object Refund(Guid bank, decimal amount, decimal tax, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), customer = "Customer D", amount, salesTax = tax, bankAccountId = bank, entry,
    };

    [Fact]
    public async Task A_refund_takes_the_returns_out_of_income_and_clears_the_tax_it_carried()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var tax = await AccountAsync(host, "2260");
        await HandPostAsync(host, (bank, 129.60m), (sales, -120m), (tax, -9.60m));
        var incomeBefore = await BalanceAsync(host, "4000");

        var saved = await host.PostAsync("/api/guided/customer-money/refund", Refund(bank, 129.60m, 9.60m, Mode("new")));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(0m, await BalanceAsync(host, "1000"));
        Assert.Equal(0m, await BalanceAsync(host, "2260"));
        Assert.Equal(120m, await BalanceAsync(host, "4900"));
        Assert.Equal(incomeBefore, await BalanceAsync(host, "4000"));
        Assert.Equal(0m, await BalanceAsync(host, "4000") + await BalanceAsync(host, "4900"));
    }

    [Fact]
    public async Task A_refund_whose_tax_is_more_than_the_refund_is_refused_and_posts_nothing()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        await HandPostAsync(host, (bank, 129.60m), (sales, -129.60m));
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/customer-money/refund", Refund(bank, 100m, 150m, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(129.60m, await BalanceAsync(host, "1000"));
    }

    private static object Chargeback(Guid bank, decimal amount, decimal fee, Guid? feeAccount, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), description = "Dec 9 sale", amount, fee, feeAccountId = feeAccount,
        bankAccountId = bank, entry,
    };

    [Fact]
    public async Task A_chargeback_takes_the_sale_back_out_of_income_and_posts_the_fee_once()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var fee = await AccountAsync(host, "6200");
        await HandPostAsync(host, (bank, 200m), (sales, -200m));

        var saved = await host.PostAsync("/api/guided/customer-money/chargeback", Chargeback(bank, 200m, 15m, fee, Mode("new")));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(200m, await BalanceAsync(host, "4900"));
        Assert.Equal(0m, await BalanceAsync(host, "4000") + await BalanceAsync(host, "4900"));
        Assert.Equal(15m, await BalanceAsync(host, "6200"));
        Assert.Equal(-15m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task A_chargeback_fee_without_an_expense_account_is_refused_and_posts_nothing()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        await HandPostAsync(host, (bank, 200m), (sales, -200m));
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/customer-money/chargeback", Chargeback(bank, 200m, 15m, null, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "4900"));
    }

    private static object Deposit(Guid bank, decimal amount, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), customer = "Customer E", amount, bankAccountId = bank, entry,
    };

    [Fact]
    public async Task A_customer_deposit_is_held_in_a_new_2500_and_is_not_income()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");

        var saved = await host.PostAsync("/api/guided/customer-money/deposit", Deposit(bank, 1000m, Mode("new")));

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(1000m, await BalanceAsync(host, "1000"));
        Assert.Equal(-1000m, await BalanceAsync(host, "2500"));
        Assert.Equal(0m, await BalanceAsync(host, "4000"));
        var held = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == "2500");
        Assert.Equal("Customer Deposits", held.GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_users_own_2500_is_left_alone_and_the_deposit_is_refused()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await host.WithServicesAsync(s => s.GetRequiredService<AccountOnFirstUse>()
            .EnsureAsync("2500", "Owner Draw", AccountType.Liability));
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/customer-money/deposit", Deposit(bank, 1000m, Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "1000"));
        var own = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Single(a => a.GetProperty("code").GetString() == "2500");
        Assert.Equal("Owner Draw", own.GetProperty("name").GetString());
    }
}
