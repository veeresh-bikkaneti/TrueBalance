using Application.Expenses;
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
/// BG-236: a business-card expense with no matching statement line posts Dr the expense category
/// and Cr the card payable account the person picked, with its audit row. Before the fix the post
/// was refused with "import the statement line first", a line no 3-day window could ever match.
/// </summary>
public sealed class BusinessCardPostingTests
{
    private static readonly MaskingPiiMasker Masker = new();

    private static PostExpense Poster(IExpenseStore expenses, InMemoryLedgerStore ledger, FakeClock clock)
        => new(expenses, ledger, clock, Masker, new FakeVendorPaymentStore(), new DomainEventDispatcher(ledger),
            new FakeVendorStore(), new FakeImportStore());

    private static (InMemoryLedgerStore Ledger, Account Card, Account Supplies) LedgerWithCard()
    {
        var period = LedgerTestData.YearPeriod();
        var card = new Account { Code = "2300", Name = "Fake Card Payable", Type = AccountType.Liability };
        var supplies = new Account { Code = "5800", Name = "Fake Supplies", Type = AccountType.Expense };
        var store = LedgerTestData.StoreWith(period, new[] { card, supplies });
        return (store, card, supplies);
    }

    private static async Task<ExpenseRecord> CardExpenseAsync(FakeExpenseStore expenses, FakeClock clock,
        Account supplies, Account card)
    {
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Office shop", 75m, "Office supplies",
            PaidWith.BusinessCard, true, null, clock.UtcNow);
        expense.SetCategory(supplies.Id);
        expense.SetCreditAccount(card.Id);
        await expenses.AddAsync(expense);
        return expense;
    }

    [Fact]
    public async Task A_business_card_expense_with_no_match_posts_against_the_picked_card_account()
    {
        var (ledger, card, supplies) = LedgerWithCard();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var expense = await CardExpenseAsync(expenses, clock, supplies, card);

        var result = await Poster(expenses, ledger, clock).HandleAsync(expense.Id);

        Assert.True(result.Posted);
        var entry = await ledger.FindEntryAsync(result.EntryId!.Value);
        Assert.NotNull(entry);
        Assert.Equal(0m, entry!.Imbalance);
        // Dr the expense category, Cr the card payable account: the money is owed on the card.
        Assert.Single(entry.Postings, p => p.AccountId == supplies.Id && p.Amount == 75m);
        Assert.Single(entry.Postings, p => p.AccountId == card.Id && p.Amount == -75m);
        var stored = await expenses.FindAsync(expense.Id);
        Assert.Equal(ExpenseStatus.Posted, stored!.Status);
        Assert.Equal(result.EntryId, stored.PostedEntryId);
        // The audit row travels with the post.
        var audit = await ledger.GetAuditRecordsAsync(new[] { LedgerAction.ExpensePosted }, 10);
        Assert.Contains(audit, a => a.JournalEntryId == result.EntryId);
    }

    [Fact]
    public async Task A_business_card_expense_with_no_card_account_picked_is_refused_in_a_plain_sentence()
    {
        var (ledger, card, supplies) = LedgerWithCard();
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Office shop", 75m, "Office supplies",
            PaidWith.BusinessCard, true, null, clock.UtcNow);
        expense.SetCategory(supplies.Id);
        await expenses.AddAsync(expense);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(expense.Id));
        Assert.Equal("Pick the account this came out of first.", ex.Message);
        Assert.Equal(ExpenseStatus.ReadyToPost, (await expenses.FindAsync(expense.Id))!.Status);
    }

    [Fact]
    public async Task A_card_account_that_is_not_a_liability_is_refused()
    {
        var (ledger, card, supplies) = LedgerWithCard();
        var cash = new Account { Code = "1000", Name = "Fake Checking", Type = AccountType.Asset };
        ledger.AddAccount(cash);
        var expenses = new FakeExpenseStore();
        var clock = new FakeClock();
        var expense = await CardExpenseAsync(expenses, clock, supplies, cash);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() => Poster(expenses, ledger, clock).HandleAsync(expense.Id));
        Assert.Contains("not a liability account", ex.Message, StringComparison.Ordinal);
    }
}
