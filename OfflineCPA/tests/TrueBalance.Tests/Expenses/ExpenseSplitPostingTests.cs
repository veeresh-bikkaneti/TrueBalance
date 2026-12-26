using Application.Expenses;
using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;

namespace TrueBalance.Tests.Expenses;

/// <summary>
/// One expense filed under several categories posts as one balanced entry with one line per
/// category, and split lines that do not add up are refused before anything posts.
/// Unrun in this environment: global.json pins SDK 8.0.100 and only 9.0.315 is installed.
/// </summary>
public sealed class ExpenseSplitPostingTests
{
    private static readonly MaskingPiiMasker Masker = new();

    private static PostExpense Poster(IExpenseStore expenses, InMemoryLedgerStore ledger, FakeClock clock)
        => new(expenses, ledger, clock, Masker, new FakeVendorPaymentStore(), new DomainEventDispatcher(ledger),
            new FakeVendorStore(), new FakeImportStore());

    private static (InMemoryLedgerStore Ledger, Account Cash, Account Meals, Account Supplies, Account Fuel)
        LedgerWithAccounts()
    {
        var period = LedgerTestData.YearPeriod();
        var cash = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        var meals = new Account { Code = "5000", Name = "Fake Meals", Type = AccountType.Expense };
        var supplies = new Account { Code = "5100", Name = "Fake Supplies", Type = AccountType.Expense };
        var fuel = new Account { Code = "5200", Name = "Fake Fuel", Type = AccountType.Expense };
        var store = LedgerTestData.StoreWith(period, new[] { cash, meals, supplies, fuel });
        return (store, cash, meals, supplies, fuel);
    }

    [Fact]
    public async Task An_expense_with_three_split_lines_posts_one_balanced_entry()
    {
        var (ledger, cash, meals, supplies, fuel) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Mixed receipt", 30m, "Mixed receipt",
            PaidWith.Cash, true, null, clock.UtcNow);
        expense.SetCreditAccount(cash.Id);
        await expenses.AddAsync(expense);

        var lines = new[]
        {
            new SplitLine(meals.Id, 10m),
            new SplitLine(supplies.Id, 12.5m),
            new SplitLine(fuel.Id, 7.5m),
        };

        var result = await Poster(expenses, ledger, clock).HandleAsync(expense.Id, splitLines: lines);

        Assert.True(result.Posted);
        var entry = await ledger.FindEntryAsync(result.EntryId!.Value);
        Assert.NotNull(entry);
        Assert.Equal(0m, entry!.Imbalance);
        // One line per category plus the single credit line, all inside one entry.
        Assert.Equal(4, entry.Postings.Count);
        Assert.Single(entry.Postings, p => p.AccountId == cash.Id && p.Amount == -30m);
        Assert.Single(entry.Postings, p => p.AccountId == meals.Id && p.Amount == 10m);
        Assert.Single(entry.Postings, p => p.AccountId == supplies.Id && p.Amount == 12.5m);
        Assert.Single(entry.Postings, p => p.AccountId == fuel.Id && p.Amount == 7.5m);
        var row = await expenses.FindAsync(expense.Id);
        Assert.Equal(ExpenseStatus.Posted, row!.Status);
        // The row keeps the first category, so the expense list and the CPA packet name one
        // instead of saying none was picked. The entry above holds the full detail.
        Assert.Equal(meals.Id, row.CategoryAccountId);
    }

    [Fact]
    public async Task Split_lines_that_do_not_add_up_to_the_expense_are_refused()
    {
        var (ledger, cash, meals, supplies, _) = LedgerWithAccounts();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Mixed receipt", 30m, "Mixed receipt",
            PaidWith.Cash, true, null, clock.UtcNow);
        expense.SetCreditAccount(cash.Id);
        await expenses.AddAsync(expense);

        // 10.00 + 12.50 is 7.50 short of the 30.00 expense.
        var refused = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            Poster(expenses, ledger, clock).HandleAsync(expense.Id,
                splitLines: new[] { new SplitLine(meals.Id, 10m), new SplitLine(supplies.Id, 12.5m) }));

        Assert.Contains("expense amount", refused.Message, StringComparison.Ordinal);
        var unchanged = await expenses.FindAsync(expense.Id);
        Assert.Equal(ExpenseStatus.ReadyToPost, unchanged!.Status);
        Assert.Null(unchanged.PostedEntryId);
    }
}
