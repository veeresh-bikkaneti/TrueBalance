using System.Net;
using System.Text.Json;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-380: a loan payment split into principal and interest, through the real HTTP host and EF store, on fresh sole proprietor
/// books. Covers the preview that creates nothing, a new loan on code 2100, a later payment on the picked loan with no interest
/// line, and the lock, which leaves no new loan account behind.
/// </summary>
public sealed class LoanPaymentRouteTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 18);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "truebalance-loan-payment", Guid.NewGuid().ToString("N"));

    public LoanPaymentRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<TestHost> OpenAsync(string kind = "sole-proprietor")
    {
        var host = await TestHost.OpenFreshAsync(_root);
        await host.PostAsync("/api/books/setup", new { kind });
        await host.PostAsync("/api/vault/setup", new { passphrase = "fake passphrase for tests" });
        return host;
    }

    private static async Task<Guid> AccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == code).GetProperty("accountId").GetGuid();

    private static async Task<int> AccountCountAsync(TestHost host)
        => (await host.GetAsync("/api/ledger/accounts")).GetArrayLength();

    private static async Task<bool> HasAccountAsync(TestHost host, string code)
        => (await host.GetAsync("/api/ledger/accounts")).EnumerateArray().Any(a => a.GetProperty("code").GetString() == code);

    /// <summary>The raw signed balance from the ledger. Debits are positive. An account with no postings reads as zero.</summary>
    private static async Task<decimal> BalanceAsync(TestHost host, string code)
    {
        var row = (await host.GetAsync("/api/ledger/balances")).EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("code").GetString() == code);
        return row.ValueKind == JsonValueKind.Undefined ? 0m : row.GetProperty("balance").GetDecimal();
    }

    private static Task<int> EntryCountAsync(TestHost host)
        => host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().JournalEntries.CountAsync());

    /// <summary>Posts a plain entry, the way an earlier sale or a filed bank line looks, so a period exists to lock.</summary>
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

    private static object Payment(Guid bank, decimal payment, decimal interest, Guid? loan, string? newLoan, object entry) => new
    {
        date = Day.ToString("yyyy-MM-dd"), paymentAmount = payment, interestAmount = interest, loanAccountId = loan,
        newLoanName = newLoan, bankAccountId = bank, entry,
    };

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    private static object PaymentWithInterest(Guid bank, decimal payment, decimal interest, string? interestCode, string newLoan) => new
    {
        date = Day.ToString("yyyy-MM-dd"), paymentAmount = payment, interestAmount = interest, loanAccountId = (Guid?)null,
        newLoanName = newLoan, bankAccountId = bank, entry = Mode("new"), interestAccountCode = interestCode,
    };

    [Fact]
    public async Task Choosing_6340_posts_the_interest_there_and_the_balances_follow()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var body = PaymentWithInterest(bank, 450m, 120m, "6340", "Truck Loan");

        var preview = await host.PostAsync("/api/guided/loan-payments/preview", body);
        Assert.Contains(preview.GetProperty("entry").GetProperty("lines").EnumerateArray(),
            l => l.GetProperty("code").GetString() == "6340");

        await host.PostAsync("/api/guided/loan-payments", body);

        Assert.Equal(120m, await BalanceAsync(host, "6340"));
        Assert.Equal(0m, await BalanceAsync(host, "6350"));
        Assert.Equal(330m, await BalanceAsync(host, "2100"));
        Assert.Equal(-450m, await BalanceAsync(host, "1000"));
        var overview = await host.GetAsync("/api/guided/loan-payments");
        Assert.Equal("6350", overview.GetProperty("interestAccountCode").GetString());
        Assert.Equal(new[] { "6340", "6350" },
            overview.GetProperty("interestAccounts").EnumerateArray().Select(a => a.GetProperty("code").GetString()!).ToArray());
    }

    [Fact]
    public async Task A_code_outside_the_interest_list_is_refused_and_nothing_is_added_or_posted()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var accountsBefore = await AccountCountAsync(host);
        var before = await EntryCountAsync(host);
        // 6330 Mortgage Interest is a real account in the chart, just not one this screen offers.
        var body = PaymentWithInterest(bank, 450m, 120m, "6330", "Truck Loan");

        var preview = await host.PostResponseAsync("/api/guided/loan-payments/preview", body);
        var saved = await host.PostResponseAsync("/api/guided/loan-payments", body);

        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        Assert.Contains("Pick an interest account", await saved.Content.ReadAsStringAsync());
        Assert.Equal(accountsBefore, await AccountCountAsync(host));
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.False(await HasAccountAsync(host, "2100"));
        Assert.Equal(0m, await BalanceAsync(host, "6330"));
    }

    [Fact]
    public async Task The_overview_balance_of_a_loan_matches_what_is_still_owed_after_a_payment()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var loan = await AccountAsync(host, "2000");
        await HandPostAsync(host, (bank, 1000m), (loan, -1000m)); // borrow 1000 on 2000, so the loan reads as a credit balance
        await host.PostAsync("/api/guided/loan-payments", Payment(bank, 200m, 0m, loan, null, Mode("new")));

        var overview = await host.GetAsync("/api/guided/loan-payments");
        var row = overview.GetProperty("loanAccounts").EnumerateArray()
            .Single(a => a.GetProperty("accountId").GetGuid() == loan);

        Assert.Equal("2000", row.GetProperty("code").GetString());
        Assert.Equal(800m, row.GetProperty("balance").GetDecimal());
        Assert.Equal(-(await BalanceAsync(host, "2000")), row.GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task Fresh_books_preview_adds_nothing_and_the_save_splits_the_payment_onto_a_new_2100_loan_and_6350_interest()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var accountsBefore = await AccountCountAsync(host);
        var before = await EntryCountAsync(host);
        var body = Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"));

        var preview = await host.PostAsync("/api/guided/loan-payments/preview", body);

        Assert.True(preview.GetProperty("entry").GetProperty("balances").GetBoolean());
        Assert.Equal(3, preview.GetProperty("entry").GetProperty("lines").GetArrayLength());
        Assert.Equal(330m, preview.GetProperty("principal").GetDecimal());
        Assert.Contains(preview.GetProperty("entry").GetProperty("lines").EnumerateArray(),
            l => l.GetProperty("code").GetString() == "2100" && l.GetProperty("willBeAdded").GetBoolean());
        Assert.Equal(accountsBefore, await AccountCountAsync(host));
        Assert.Equal(before, await EntryCountAsync(host));

        var saved = await host.PostAsync("/api/guided/loan-payments", body);

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(before + 1, await EntryCountAsync(host));
        Assert.Equal(-450m, await BalanceAsync(host, "1000"));
        Assert.Equal(330m, await BalanceAsync(host, "2100"));
        Assert.Equal(120m, await BalanceAsync(host, "6350"));
        Assert.Equal(accountsBefore + 1, await AccountCountAsync(host));
    }

    [Fact]
    public async Task A_later_payment_picks_the_existing_loan_and_zero_interest_leaves_the_interest_line_out()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        await host.PostAsync("/api/guided/loan-payments", Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new")));
        var loan = await AccountAsync(host, "2100");

        var preview = await host.PostAsync("/api/guided/loan-payments/preview", Payment(bank, 200m, 0m, loan, null, Mode("new")));
        Assert.Equal(2, preview.GetProperty("entry").GetProperty("lines").GetArrayLength());

        await host.PostAsync("/api/guided/loan-payments", Payment(bank, 200m, 0m, loan, null, Mode("new")));

        Assert.Equal(530m, await BalanceAsync(host, "2100"));
        Assert.Equal(120m, await BalanceAsync(host, "6350"));
        Assert.Equal(-650m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task A_locked_period_refuses_the_loan_payment_and_leaves_no_new_loan_account()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        // A period appears once something is posted in it, as on the card payout lock test.
        await HandPostAsync(host, (bank, 100m), (sales, -100m));
        var period = (await host.GetAsync("/api/ledger/periods")).EnumerateArray()
            .Single(p => p.GetProperty("startDate").GetString()!.StartsWith("2026-12", StringComparison.Ordinal));
        await host.PostAsync($"/api/ledger/periods/{period.GetProperty("id").GetGuid()}/lock");
        var accountsBefore = await AccountCountAsync(host);
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(accountsBefore, await AccountCountAsync(host));
        Assert.False(await HasAccountAsync(host, "2100"));
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.Equal(0m, await BalanceAsync(host, "6350"));
        Assert.Equal(100m, await BalanceAsync(host, "1000")); // only the setup posting; the loan payment did not post
    }

    [Fact]
    public async Task On_s_corporation_books_a_new_loan_skips_the_held_2100_and_leaves_notes_payable_alone()
    {
        await using var host = await OpenAsync("s-corporation");
        var bank = await AccountAsync(host, "1000");

        var preview = await host.PostAsync("/api/guided/loan-payments/preview", Payment(bank, 450m, 120m, null, "Bank Note", Mode("new")));
        Assert.Contains(preview.GetProperty("entry").GetProperty("lines").EnumerateArray(),
            l => l.GetProperty("code").GetString() == "2101" && l.GetProperty("willBeAdded").GetBoolean());

        await host.PostAsync("/api/guided/loan-payments", Payment(bank, 450m, 120m, null, "Bank Note", Mode("new")));

        Assert.Equal(-450m, await BalanceAsync(host, "1000"));
        Assert.Equal(330m, await BalanceAsync(host, "2101"));
        Assert.Equal(0m, await BalanceAsync(host, "2100"));
        Assert.Equal(120m, await BalanceAsync(host, "5700"));
        var notesPayable = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "2100");
        Assert.Equal("Notes Payable", notesPayable.GetProperty("name").GetString());
    }
}
