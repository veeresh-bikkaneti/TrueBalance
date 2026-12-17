using Application.Expenses;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using Domain.Pii;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;

namespace TrueBalance.Tests.Expenses;

/// <summary>An expense can only be filed under an expense account, so a bank or loan can't be debited by mistake.</summary>
public sealed class ExpenseCategoryTypeTests
{
    private static readonly DateTime Now = new(2026, 1, 22, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(AccountType.Asset)]
    [InlineData(AccountType.Liability)]
    [InlineData(AccountType.Equity)]
    [InlineData(AccountType.Revenue)]
    public async Task A_category_that_is_not_an_expense_account_is_refused(AccountType type)
    {
        var (update, expense, _) = await Setup(type);

        var refused = await Assert.ThrowsAsync<LedgerRuleException>(
            () => update.HandleAsync(new UpdateExpenseCommand(expense.Id, ChosenId, null, null, null, null)));

        Assert.Contains("expense account", refused.Message);
        Assert.Null(expense.CategoryAccountId);
    }

    [Fact]
    public async Task An_expense_account_is_accepted()
    {
        var (update, expense, _) = await Setup(AccountType.Expense);

        var saved = await update.HandleAsync(new UpdateExpenseCommand(expense.Id, ChosenId, null, null, null, null));

        Assert.Equal(ChosenId, saved.CategoryAccountId);
    }

    private static readonly Guid ChosenId = Guid.NewGuid();

    private static async Task<(UpdateExpense Update, ExpenseRecord Expense, FakeExpenseStore Store)> Setup(AccountType type)
    {
        var chosen = new Account { Id = ChosenId, Code = "5000", Name = "Fake Account", Type = type };
        var ledger = LedgerTestData.StoreWith(LedgerTestData.YearPeriod(), new[] { chosen });
        var store = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(new DateOnly(2026, 1, 9), "Taxi", 23m, "Note", PaidWith.Cash, false, null, Now);
        await store.AddAsync(expense);
        return (new UpdateExpense(store, ledger, new FakeImportStore(), new KeepText(), new FakeClock()), expense, store);
    }

    private sealed class KeepText : IPiiMasker
    {
        public string Mask(string text) => text;
        public PiiMaskingResult MaskDetailed(string text) => new(text, Array.Empty<MaskedValue>());
        public void Reload() { }
    }
}
