using System.Text.Json;
using Application.Ledger;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Contract;

namespace TrueBalance.Tests.Expenses;

/// <summary>TD-055: Edit and Delete on an expense row. Nothing posted is ever lost, and no money counts twice.</summary>
public sealed partial class HouseholdBooksTests
{
    /// <summary>One account's balance, after checking the whole trial balance still nets to zero.</summary>
    private static async Task<decimal> BalancedAsync(TestHost host, string code)
    {
        var all = (await host.GetAsync("/api/ledger/balances")).EnumerateArray().ToList();
        Assert.Equal(0m, all.Sum(a => a.GetProperty("balance").GetDecimal()));
        return all.Where(a => a.GetProperty("code").GetString() == code).Sum(a => a.GetProperty("balance").GetDecimal());
    }

    private static async Task<JsonElement> OnlyExpenseAsync(TestHost host)
        => (await host.GetAsync("/api/expenses")).EnumerateArray().Single();

    private static object Details(string date = "2026-03-02", string paidTo = "Sample clinic", decimal amount = 300m)
        => new { date, paidTo, amount };

    private static async Task<JsonElement> DeleteAsync(TestHost host, Guid expense)
    {
        var response = await host.DeleteResponseAsync($"/api/expenses/{expense}");
        var body = await TestHost.BodyAsync(response);
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body).RootElement;
    }

    private static Guid RowId(JsonElement row) => row.GetProperty("row").GetProperty("id").GetGuid();
    private static string? RowStatus(JsonElement row) => row.GetProperty("row").GetProperty("status").GetString();

    private static async Task LockAsync(TestHost host, string month)
    {
        var period = (await host.GetAsync("/api/ledger/periods")).EnumerateArray()
            .Single(p => p.GetProperty("startDate").GetString()!.StartsWith(month, StringComparison.Ordinal));
        await host.PostAsync($"/api/ledger/periods/{period.GetProperty("id").GetGuid()}/lock");
    }

    [Fact]
    public async Task Deleting_a_posted_expense_reverses_it_keeps_the_record_and_frees_its_bank_line()
    {
        await using var host = await OpenAsync();
        var expense = await AddExpenseAsync(host);
        var entry = (await PickAndPostAsync(host, expense, "5400", "1000")).GetProperty("entryId").GetGuid();
        var batch = await StatementAsync(host, await IdAsync(host, "1000"), "-300.00");
        var line = RowId(await RowAsync(host, batch));
        await host.PostAsync($"/api/imports/rows/{line}/match", new { entryId = entry });

        var result = await DeleteAsync(host, expense);

        Assert.True(result.GetProperty("reversed").GetBoolean());
        Assert.Empty((await host.GetAsync("/api/expenses")).EnumerateArray());
        Assert.Equal(2, await EntriesAsync(host));
        Assert.Equal(0m, await BalancedAsync(host, "5400"));
        var kept = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().Expenses.SingleAsync());
        Assert.Equal((ExpenseStatus.Deleted, (Guid?)entry), (kept.Status, kept.PostedEntryId));

        // The freed line is ordinary again: nothing claims it, and it posts once on its own.
        var freed = await RowAsync(host, batch);
        Assert.Equal("pending", RowStatus(freed));
        Assert.Null(Booked(freed));
        await host.PostAsync($"/api/imports/rows/{line}/post", new { categoryAccountId = await IdAsync(host, "5400"), reviewed = true });
        Assert.Equal(300m, await BalancedAsync(host, "5400"));

        Assert.False((await host.DeleteResponseAsync($"/api/expenses/{expense}")).IsSuccessStatusCode);
        Assert.False((await host.PutResponseAsync($"/api/expenses/{expense}/details", Details(amount: 1m))).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Deleting_an_unposted_expense_removes_it_and_the_paper_can_be_added_again()
    {
        await using var host = await OpenAsync();
        await DeleteAsync(host, await AddExpenseAsync(host));

        Assert.Equal(0, await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().Expenses.CountAsync()));
        Assert.Equal(0, await EntriesAsync(host));
        var paper = (await host.GetAsync("/api/papers")).EnumerateArray().Single().GetProperty("id").GetGuid();
        await host.PostAsync($"/api/papers/{paper}/add", new { });
        Assert.Equal(300m, (await OnlyExpenseAsync(host)).GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task A_matched_expense_can_go_or_change_and_the_bank_line_entry_never_moves()
    {
        await using var host = await OpenAsync();
        var batch = await StatementAsync(host, await IdAsync(host, "1000"), "-300.00");
        await host.PostAsync($"/api/imports/rows/{RowId(await RowAsync(host, batch))}/post",
            new { categoryAccountId = await IdAsync(host, "5400"), reviewed = true });
        var expense = await AddExpenseAsync(host);
        Assert.Equal("matched", (await OnlyExpenseAsync(host)).GetProperty("status").GetString());

        await host.PutAsync($"/api/expenses/{expense}/details", Details(amount: 310m));
        var apart = await OnlyExpenseAsync(host);
        Assert.Equal(("readyToPost", "debitOrBank"), (apart.GetProperty("status").GetString(), apart.GetProperty("paidWith").GetString()));
        await host.PutAsync($"/api/expenses/{expense}/details", Details());
        Assert.Equal("matched", (await OnlyExpenseAsync(host)).GetProperty("status").GetString());

        var result = await DeleteAsync(host, expense);

        Assert.False(result.GetProperty("reversed").GetBoolean());
        Assert.Equal("posted", RowStatus(await RowAsync(host, batch)));
        Assert.Equal(1, await EntriesAsync(host));
        Assert.Equal(300m, await BalancedAsync(host, "5400"));
    }

    [Fact]
    public async Task Editing_a_posted_expense_reverses_and_reposts_and_its_bank_line_matches_the_new_entry_once()
    {
        await using var host = await OpenAsync();
        var expense = await AddExpenseAsync(host);
        var first = (await PickAndPostAsync(host, expense, "5400", "1000")).GetProperty("entryId").GetGuid();
        var batch = await StatementAsync(host, await IdAsync(host, "1000"), "-300.00");
        var line = RowId(await RowAsync(host, batch));
        await host.PostAsync($"/api/imports/rows/{line}/match", new { entryId = first });

        await host.PutAsync($"/api/expenses/{expense}/details", Details());
        Assert.Equal(1, await EntriesAsync(host)); // nothing changed, so nothing posted

        await host.PutAsync($"/api/expenses/{expense}/details", Details(paidTo: "Another name entirely"));
        Assert.Equal(1, await EntriesAsync(host)); // a payee typo moves no money and keeps the bank line
        Assert.Equal("posted", RowStatus(await RowAsync(host, batch)));

        await host.PutAsync($"/api/expenses/{expense}/details", Details(date: "2026-03-03"));

        var second = (await OnlyExpenseAsync(host)).GetProperty("postedEntryId").GetGuid();
        Assert.NotEqual(first, second);
        Assert.Equal(3, await EntriesAsync(host));
        var freed = await RowAsync(host, batch);
        Assert.Equal("pending", RowStatus(freed));
        Assert.Equal(second.ToString(), Booked(freed));
        await host.PostAsync($"/api/imports/rows/{line}/match", new { entryId = second });
        Assert.Equal(300m, await BalancedAsync(host, "5400"));
        Assert.Equal(-300m, await BalancedAsync(host, "1000"));

        await host.PutAsync($"/api/expenses/{expense}/details", Details(date: "2026-03-03", amount: 250.50m));
        Assert.Equal(250.50m, await BalancedAsync(host, "5400"));
        Assert.Null(Booked(await RowAsync(host, batch))); // 300 is not 250.50, so the line waits on its own
    }

    [Fact]
    public async Task A_locked_period_refuses_both_and_leaves_every_entry_as_it_was()
    {
        await using var host = await OpenAsync();
        var expense = await AddExpenseAsync(host);
        var entry = (await PickAndPostAsync(host, expense, "5400", "1000")).GetProperty("entryId").GetGuid();
        await host.PostAsync("/api/money-in", new
        {
            date = "2026-04-02", receivedFrom = "Sample payer", amount = 5m, intoAccountId = await IdAsync(host, "1000"),
            categoryAccountId = await IdAsync(host, "4000"), entry = new { mode = "new" },
        });
        async Task UntouchedAsync(HttpResponseMessage refused)
        {
            Assert.False(refused.IsSuccessStatusCode);
            Assert.Equal(2, await EntriesAsync(host));
            Assert.Equal(300m, await BalancedAsync(host, "5400"));
            var row = await OnlyExpenseAsync(host);
            Assert.Equal((entry, "2026-03-02"), (row.GetProperty("postedEntryId").GetGuid(), row.GetProperty("date").GetString()));
        }

        // The new date is locked: the reversal had already run, and must roll back with it.
        await LockAsync(host, "2026-04");
        await UntouchedAsync(await host.PutResponseAsync($"/api/expenses/{expense}/details", Details(date: "2026-04-02")));

        await LockAsync(host, "2026-03");
        await UntouchedAsync(await host.PutResponseAsync($"/api/expenses/{expense}/details", Details(amount: 1m)));
        await UntouchedAsync(await host.DeleteResponseAsync($"/api/expenses/{expense}"));
    }

    [Fact]
    public async Task A_linked_insurance_deposit_shows_on_the_row_guards_the_amount_and_goes_back_on_delete()
    {
        await using var host = await OpenAsync();
        var expense = await AddExpenseAsync(host);
        await PickAndPostAsync(host, expense, "5400", "1000");
        Assert.Equal(JsonValueKind.Null, (await OnlyExpenseAsync(host)).GetProperty("insuranceDeposit").ValueKind);
        var deposit = (await host.PostAsync("/api/money-in", new
        {
            date = "2026-04-02", receivedFrom = "Sample insurer", amount = 120m, intoAccountId = await IdAsync(host, "1000"),
            categoryAccountId = await IdAsync(host, "4100"), entry = new { mode = "new" },
        })).GetProperty("entryId").GetGuid();
        // The exact address the screen asks, lower-case role and all.
        var offered = await host.GetAsync($"/api/links/candidates?accountId={await IdAsync(host, "1000")}&amount=120&date=2026-04-02&role=tag");
        Assert.Equal(deposit, offered.EnumerateArray().Single().GetProperty("entryId").GetGuid());
        await host.PatchAsync($"/api/expenses/{expense}", new { insuranceAnswer = "yes" });
        await host.PostAsync($"/api/expenses/{expense}/insurance", new { depositEntryId = deposit });

        var shown = (await OnlyExpenseAsync(host)).GetProperty("insuranceDeposit");
        Assert.Equal((deposit, "2026-04-02", 120m), (shown.GetProperty("entryId").GetGuid(),
            shown.GetProperty("date").GetString(), shown.GetProperty("amount").GetDecimal()));

        await Assert.ThrowsAsync<LedgerRuleException>(() => host.WithServicesAsync(s => s.GetRequiredService<ReverseEntry>()
            .HandleAsync(new ReverseEntryCommand(deposit, new DateOnly(2026, 4, 2), "Wrong deposit", "local"))));

        var refused = await host.PutResponseAsync($"/api/expenses/{expense}/details", Details(amount: 90m));
        Assert.Contains("insurance deposit is linked", await TestHost.BodyAsync(refused), StringComparison.Ordinal);
        await host.PutAsync($"/api/expenses/{expense}/details", Details(paidTo: "Sample dentist"));
        Assert.Equal(180m, await BalancedAsync(host, "5400"));

        await DeleteAsync(host, expense);
        Assert.Equal(0m, await BalancedAsync(host, "5400"));
        Assert.Equal(-120m, await BalancedAsync(host, "4100"));
    }

    [Fact]
    public async Task Insurance_only_lowers_healthcare_once_the_bank_line_is_posted_there_and_holds_it_there()
    {
        await using var host = await OpenAsync();
        var (checking, health) = (await IdAsync(host, "1000"), await IdAsync(host, "5400"));
        var batch = await StatementAsync(host, checking, "-300.00");
        var expense = await AddExpenseAsync(host); // matched to a line that is not posted yet
        await host.PutAsync($"/api/expenses/{expense}", new { categoryAccountId = health });
        var deposit = (await host.PostAsync("/api/money-in", new
        {
            date = "2026-04-02", receivedFrom = "Sample insurer", amount = 120m, intoAccountId = checking,
            categoryAccountId = await IdAsync(host, "4100"), entry = new { mode = "new" },
        })).GetProperty("entryId").GetGuid();
        await host.PatchAsync($"/api/expenses/{expense}", new { insuranceAnswer = "yes" });

        var early = await host.PostResponseAsync($"/api/expenses/{expense}/insurance", new { depositEntryId = deposit });
        Assert.Contains("not in Healthcare", await TestHost.BodyAsync(early), StringComparison.Ordinal);
        Assert.Equal(0m, await BalancedAsync(host, "5400"));

        var line = RowId(await RowAsync(host, batch));
        await host.PostAsync($"/api/imports/rows/{line}/post", new { categoryAccountId = health, reviewed = true });
        await host.PostAsync($"/api/expenses/{expense}/insurance", new { depositEntryId = deposit });
        Assert.Equal(180m, await BalancedAsync(host, "5400"));

        var moved = await host.PutResponseAsync($"/api/expenses/{expense}", new { categoryAccountId = await IdAsync(host, "5200") });
        Assert.False(moved.IsSuccessStatusCode);
        var bankEntry = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().StagedRows
            .Where(r => r.Id == line).Select(r => r.JournalEntryId).SingleAsync());
        await Assert.ThrowsAsync<LedgerRuleException>(() => host.WithServicesAsync(s => s.GetRequiredService<ReverseEntry>()
            .HandleAsync(new ReverseEntryCommand(bankEntry!.Value, new DateOnly(2026, 3, 2), "Wrong line", "local"))));
        Assert.Equal(180m, await BalancedAsync(host, "5400"));

        Assert.Contains("insurance deposit is back", (await DeleteAsync(host, expense)).GetProperty("note").GetString(), StringComparison.Ordinal);
        Assert.Equal(300m, await BalancedAsync(host, "5400"));
    }

    [Fact]
    public async Task Editing_keeps_split_lines_and_the_vendor_and_refuses_a_new_split_amount()
    {
        await using var host = await OpenAsync("sole-proprietor");
        var expense = await AddExpenseAsync(host, "Cash", "Sample job");
        var categories = (await host.GetAsync("/api/ledger/accounts")).EnumerateArray()
            .Where(a => a.GetProperty("type").GetString() == "expense" && a.GetProperty("isActive").GetBoolean())
            .Select(a => (Id: a.GetProperty("accountId").GetGuid(), Code: a.GetProperty("code").GetString()!)).Take(2).ToList();
        await host.PutAsync($"/api/expenses/{expense}", new { creditAccountId = await IdAsync(host, "1000") });
        var entry = (await host.PostAsync($"/api/expenses/{expense}/post", new
        {
            splitLines = new[] { new { categoryAccountId = categories[0].Id, amount = 100m }, new { categoryAccountId = categories[1].Id, amount = 200m } },
        })).GetProperty("entryId").GetGuid();
        var vendor = (await host.PostAsync("/api/vendors", new { name = "Sample clinic" })).GetProperty("id").GetGuid();
        await host.WithServicesAsync(async s =>
        {
            var store = s.GetRequiredService<IVendorPaymentStore>();
            await store.AddAsync(VendorPayment.Create(vendor, entry, PaidBy.BankOrCash, DateTime.UtcNow));
            await store.SaveAsync();
            return 0;
        });

        var refused = await host.PutResponseAsync($"/api/expenses/{expense}/details", Details(amount: 90m));
        Assert.Contains("split", await TestHost.BodyAsync(refused), StringComparison.Ordinal);
        await host.PutAsync($"/api/expenses/{expense}/details", Details(date: "2026-03-05"));

        Assert.Equal(100m, await BalancedAsync(host, categories[0].Code));
        Assert.Equal(200m, await BalancedAsync(host, categories[1].Code));
        var moved = await host.WithServicesAsync(s => s.GetRequiredService<OfflineCPADbContext>().VendorPayments.SingleAsync());
        Assert.Equal((vendor, (await OnlyExpenseAsync(host)).GetProperty("postedEntryId").GetGuid()), (moved.VendorId, moved.LedgerEntryId));
    }
}
