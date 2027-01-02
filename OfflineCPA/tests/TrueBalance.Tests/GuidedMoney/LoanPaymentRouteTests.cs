using System.Net;
using System.Text.Json;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.GuidedMoney;

/// <summary>
/// BG-380: a loan payment split into principal and interest, through the real HTTP host and EF store, on fresh sole proprietor
/// books. Covers the preview that creates nothing, a new loan on code 2100 with each of the three borrowing choices, a later
/// payment on the picked loan with no interest line, and the lock, which leaves no new loan account behind.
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
    private static Task<Guid> HandPostAsync(TestHost host, params (Guid Account, decimal Amount)[] lines)
        => HandPostOnAsync(host, Day, lines);

    private static async Task<Guid> HandPostOnAsync(TestHost host, DateOnly on, params (Guid Account, decimal Amount)[] lines)
    {
        var draft = await host.PostAsync("/api/ledger/entries", new
        {
            date = on.ToString("yyyy-MM-dd"), memo = "Hand entry",
            lines = lines.Select(l => new { accountId = l.Account, amount = l.Amount }).ToArray(),
        });
        var id = draft.GetProperty("id").GetGuid();
        await host.PostAsync($"/api/ledger/entries/{id}/post");
        return id;
    }

    /// <summary>A loan payment body. A new loan gets a starting balance of 1000 and the "before these books started" choice
    /// unless the test says otherwise; pass <c>borrowing: null</c> to leave the choice out.</summary>
    private static object Payment(Guid bank, decimal payment, decimal interest, Guid? loan, string? newLoan, object entry,
        decimal balance = 1000m, string? borrowing = "before", object? borrowEntry = null, Guid? asset = null, DateOnly? borrowedOn = null,
        decimal? borrowed = null) => new
    {
        date = Day.ToString("yyyy-MM-dd"), paymentAmount = payment, interestAmount = interest, loanAccountId = loan,
        newLoanName = newLoan, bankAccountId = bank, entry,
        startingBalance = newLoan is null ? null : (decimal?)balance,
        borrowing = newLoan is null ? null : borrowing,
        borrowEntry, borrowAssetId = asset,
        borrowedOn = borrowedOn?.ToString("yyyy-MM-dd"),
        borrowedAmount = borrowed,
    };

    private static object Mode(string mode, Guid? entryId = null) => new { mode, entryId };

    private static object PaymentWithInterest(Guid bank, decimal payment, decimal interest, string? interestCode, string newLoan) => new
    {
        date = Day.ToString("yyyy-MM-dd"), paymentAmount = payment, interestAmount = interest, loanAccountId = (Guid?)null,
        newLoanName = newLoan, bankAccountId = bank, entry = Mode("new"), interestAccountCode = interestCode,
        startingBalance = 1000m, borrowing = "before",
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
        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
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
        Assert.True(preview.GetProperty("borrowing").GetProperty("balances").GetBoolean());
        Assert.Equal(accountsBefore, await AccountCountAsync(host));
        Assert.Equal(before, await EntryCountAsync(host));

        var saved = await host.PostAsync("/api/guided/loan-payments", body);

        Assert.NotEqual(Guid.Empty, saved.GetProperty("entryId").GetGuid());
        Assert.Equal(before + 2, await EntryCountAsync(host)); // the starting balance, then the payment
        Assert.Equal(-450m, await BalanceAsync(host, "1000"));
        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
        Assert.Equal(1000m, await BalanceAsync(host, "3000"));
        Assert.Equal(120m, await BalanceAsync(host, "6350"));
        Assert.Equal(accountsBefore + 1, await AccountCountAsync(host));
    }

    [Fact]
    public async Task Before_these_books_started_credits_the_new_loan_so_2100_never_shows_a_debit()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");

        await host.PostAsync("/api/guided/loan-payments", Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 1000m));

        Assert.True(await BalanceAsync(host, "2100") <= 0m);
        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
        Assert.Equal(1000m, await BalanceAsync(host, "3000"));
    }

    [Fact]
    public async Task This_year_into_the_bank_counts_an_already_booked_deposit_once()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        // The loan deposit is already in the books as money in from 4000. The loan takes it over instead of a second deposit.
        var deposit = await HandPostAsync(host, (bank, 1000m), (sales, -1000m));

        await host.PostAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 1000m, borrowing: "bank", borrowEntry: Mode("existing", deposit), borrowedOn: Day));

        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
        Assert.Equal(0m, await BalanceAsync(host, "4000")); // moved to the loan by a reclass, not left behind
        Assert.Equal(550m, await BalanceAsync(host, "1000")); // 1000 in once, 450 out once
    }

    [Fact]
    public async Task A_deposit_weeks_before_the_payment_is_found_by_the_date_borrowed_and_counted_once()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        var borrowed = Day.AddDays(-21);
        var deposit = await HandPostOnAsync(host, borrowed, (bank, 1000m), (sales, -1000m));

        await host.PostAsync("/api/guided/loan-payments", Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"),
            borrowing: "bank", borrowEntry: Mode("existing", deposit), borrowedOn: borrowed));

        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
        Assert.Equal(0m, await BalanceAsync(host, "4000"));
        Assert.Equal(550m, await BalanceAsync(host, "1000"));
    }

    [Theory]
    [InlineData("bank", null, "Enter the date you borrowed it.")]
    [InlineData("asset", null, "Enter the date you borrowed it.")]
    [InlineData("bank", 1, "The date borrowed can't be after the payment date.")]
    [InlineData("bank", -400, "The date borrowed must be in ")]
    public async Task A_missing_or_impossible_date_borrowed_is_refused_and_nothing_is_added_or_posted(
        string borrowing, int? daysFromPayment, string message)
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var overview = await host.GetAsync("/api/guided/loan-payments");
        var asset = overview.GetProperty("assetAccounts").EnumerateArray().First().GetProperty("accountId").GetGuid();
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/loan-payments", Payment(bank, 450m, 120m, null, "Truck Loan",
            Mode("new"), borrowing: borrowing, borrowEntry: Mode("new"), asset: asset,
            borrowedOn: daysFromPayment is { } days ? Day.AddDays(days) : null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
        Assert.False(await HasAccountAsync(host, "2100"));
        Assert.Equal(before, await EntryCountAsync(host));
    }

    [Fact]
    public async Task This_year_for_an_asset_credits_the_loan_and_debits_the_asset()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var overview = await host.GetAsync("/api/guided/loan-payments");
        var asset = overview.GetProperty("assetAccounts").EnumerateArray().First();
        var assetId = asset.GetProperty("accountId").GetGuid();
        var assetCode = asset.GetProperty("code").GetString()!;

        await host.PostAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 1000m, borrowing: "asset", asset: assetId, borrowedOn: Day));

        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
        Assert.Equal(1000m, await BalanceAsync(host, assetCode));
        Assert.Equal(-450m, await BalanceAsync(host, "1000"));
    }

    /// <summary>A bank line imported the way the statement screen does it, then posted to the asset. Returns the entry the line made.</summary>
    private static async Task<Guid> ImportedPurchaseAsync(TestHost host, Guid bank, Guid asset, decimal signedAmount)
    {
        var csv = $"Date,Description,Amount\n{Day:yyyy-MM-dd},Truck dealer,{signedAmount:0.00}\n";
        var paper = await host.UploadAsync(csv, "statement.csv");
        var batch = await host.AddStatementAsync(paper, bank);
        var rowId = (await host.GetAsync($"/api/imports/{batch}/rows")).EnumerateArray().Single()
            .GetProperty("row").GetProperty("id").GetGuid();
        var posted = await host.PostAsync($"/api/imports/rows/{rowId}/post", new { categoryAccountId = asset });
        return posted.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task This_year_for_an_asset_refuses_a_purchase_paid_by_an_imported_bank_line_and_posts_nothing()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var asset = (await host.GetAsync("/api/guided/loan-payments")).GetProperty("assetAccounts").EnumerateArray().First();
        var assetId = asset.GetProperty("accountId").GetGuid();
        var assetCode = asset.GetProperty("code").GetString()!;
        // The equipment was paid from the bank statement: the imported line is posted to the asset, so the bank paid for it.
        var purchase = await ImportedPurchaseAsync(host, bank, assetId, -1000m);
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 1000m, borrowing: "asset", asset: assetId,
                borrowedOn: Day, borrowEntry: Mode("existing", purchase)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("into a bank account", await response.Content.ReadAsStringAsync());
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.False(await HasAccountAsync(host, "2100"));
        Assert.Equal(1000m, await BalanceAsync(host, assetCode));
        Assert.Equal(-1000m, await BalanceAsync(host, "1000")); // the bank line stays as imported; no reclass moved it
    }

    [Fact]
    public async Task This_year_into_the_bank_finds_the_deposit_by_the_amount_borrowed_not_the_balance_before_this_payment()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var sales = await AccountAsync(host, "4000");
        // 1000 came in. The balance before this payment is 800, so the deposit must be found by 1000, not by 800.
        var deposit = await HandPostOnAsync(host, Day, (bank, 1000m), (sales, -1000m));

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 800m, borrowing: "bank",
                borrowEntry: Mode("existing", deposit), borrowedOn: Day, borrowed: 1000m));

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(-670m, await BalanceAsync(host, "2100")); // 1000 borrowed, less the 330 principal
        Assert.Equal(0m, await BalanceAsync(host, "4000"));
        Assert.Equal(550m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task This_year_into_the_bank_refuses_an_amount_borrowed_under_the_principal()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 800m, borrowing: "bank",
                borrowEntry: Mode("new"), borrowedOn: Day, borrowed: 100m));

        Assert.False(response.IsSuccessStatusCode);
        Assert.Contains("can't be less than the principal", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task This_year_for_an_asset_links_the_purchase_already_in_the_books_and_posts_no_second_asset()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var assetAccount = (await host.GetAsync("/api/guided/loan-payments")).GetProperty("assetAccounts").EnumerateArray().First();
        var assetId = assetAccount.GetProperty("accountId").GetGuid();
        var assetCode = assetAccount.GetProperty("code").GetString()!;
        // The equipment is already booked: 1000 to the asset, paid from the bank.
        var purchase = await HandPostAsync(host, (assetId, 1000m), (bank, -1000m));

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 1000m, borrowing: "asset", asset: assetId,
                borrowedOn: Day, borrowEntry: Mode("existing", purchase)));

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(-670m, await BalanceAsync(host, "2100"));
        Assert.Equal(1000m, await BalanceAsync(host, assetCode)); // once, not twice
        Assert.Equal(-450m, await BalanceAsync(host, "1000"));
    }

    [Fact]
    public async Task Booked_assets_list_the_entry_paid_from_a_bank_line_so_the_screen_can_show_the_refusal()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var assetId = (await host.GetAsync("/api/guided/loan-payments")).GetProperty("assetAccounts").EnumerateArray().First()
            .GetProperty("accountId").GetGuid();
        // Paid from the bank statement: the imported line is the entry on the asset. Linking it is refused later, but it still lists.
        var purchase = await ImportedPurchaseAsync(host, bank, assetId, -1000m);

        var found = await host.GetAsync($"/api/guided/loan-payments/booked-assets?accountId={assetId}&amount=1000&date={Day:yyyy-MM-dd}");
        var otherAmount = await host.GetAsync($"/api/guided/loan-payments/booked-assets?accountId={assetId}&amount=900&date={Day:yyyy-MM-dd}");

        var match = Assert.Single(found.EnumerateArray());
        Assert.Equal(purchase, match.GetProperty("entryId").GetGuid());
        Assert.Equal("2026-12-18", match.GetProperty("date").GetString());
        Assert.Equal(1000m, match.GetProperty("amount").GetDecimal());
        Assert.Empty(otherAmount.EnumerateArray());
    }

    [Fact]
    public async Task A_balance_below_the_principal_is_refused_and_nothing_is_added_or_posted()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var accountsBefore = await AccountCountAsync(host);
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), balance: 200m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("The balance can't be less than the $330.00 principal in this payment.",
            await response.Content.ReadAsStringAsync());
        Assert.Equal(accountsBefore, await AccountCountAsync(host));
        Assert.Equal(before, await EntryCountAsync(host));
        Assert.False(await HasAccountAsync(host, "2100"));
    }

    [Fact]
    public async Task A_new_loan_without_a_borrowing_choice_is_refused()
    {
        await using var host = await OpenAsync();
        var bank = await AccountAsync(host, "1000");
        var before = await EntryCountAsync(host);

        var response = await host.PostResponseAsync("/api/guided/loan-payments",
            Payment(bank, 450m, 120m, null, "Truck Loan", Mode("new"), borrowing: null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Say when you borrowed it", await response.Content.ReadAsStringAsync());
        Assert.False(await HasAccountAsync(host, "2100"));
        Assert.Equal(before, await EntryCountAsync(host));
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

        Assert.Equal(-470m, await BalanceAsync(host, "2100"));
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
        Assert.Equal(-670m, await BalanceAsync(host, "2101"));
        Assert.Equal(0m, await BalanceAsync(host, "2100"));
        Assert.Equal(120m, await BalanceAsync(host, "5700"));
        var notesPayable = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .First(a => a.GetProperty("code").GetString() == "2100");
        Assert.Equal("Notes Payable", notesPayable.GetProperty("name").GetString());
    }
}
