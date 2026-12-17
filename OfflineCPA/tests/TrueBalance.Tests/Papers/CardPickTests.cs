using Application.Expenses;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Papers;

public sealed class CardPickTests
{
    [Fact]
    public async Task Picking_the_card_moves_the_match_to_the_line_on_that_card()
    {
        var cardA = LedgerTestData.MakeAccount(6, "2000", "Card A");
        var cardB = LedgerTestData.MakeAccount(7, "2010", "Card B");
        cardA.Type = cardB.Type = AccountType.Liability;
        var office = LedgerTestData.Expense();
        var period = LedgerTestData.YearPeriod();
        var ledger = LedgerTestData.StoreWith(period, new[] { office, cardA, cardB });
        var clock = new FakeClock();
        var masker = new MaskingPiiMasker();
        var post = new PostSimpleEntry(ledger, clock, masker, new DomainEventDispatcher(ledger));
        var date = new DateOnly(2026, 6, 15);
        var onA = await post.HandleAsync(new PostSimpleEntryCommand(date, "Office shop", office.Id, cardA.Id, 20m, "Paper", "local"));
        var onB = await post.HandleAsync(new PostSimpleEntryCommand(date, "Office shop", office.Id, cardB.Id, 20m, "Paper", "local"));

        var expenses = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(date, "Office shop", 20m, "Paper", PaidWith.NotKnown, true, null, clock.UtcNow);
        await expenses.AddAsync(expense);
        var update = new UpdateExpense(expenses, ledger, new FakeImportStore(), masker, clock);
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, null, PaidWith.BusinessCard));

        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, cardB.Id, null));
        Assert.Equal(onB, expense.MatchedEntryId);
        await update.HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, cardA.Id, null));
        Assert.Equal(onA, expense.MatchedEntryId);
        Assert.Equal(ExpenseStatus.Matched, expense.Status);
    }
}
