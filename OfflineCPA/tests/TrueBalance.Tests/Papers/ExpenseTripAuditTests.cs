using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Application.Mileage;

using Domain.Entities;
using Domain.Enums;

using Infrastructure.Data;
using Infrastructure.Services;

using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Ledger;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Sqlite;

using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Papers;

/// <summary>
/// BG-009: expense and trip changes write an audit row in the same save as the change. Rows hold
/// ids, status names and field names only, never free text. Fake data only.
/// </summary>
public sealed class ExpenseTripAuditTests : SqliteStoreTestBase
{
    private static readonly MaskingPiiMasker Masker = new();

    private static async Task<IReadOnlyList<LedgerAuditRecord>> RowsAsync(ILedgerStore ledger)
        => await ledger.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 100);

    [Fact]
    public async Task Adding_a_trip_by_hand_writes_one_TripCreated_row_with_ids_only()
    {
        var ledger = StoreWith(YearPeriod());
        var mileage = new FakeMileageLogStore();

        var id = await new AddTrip(mileage, Masker, ledger, new FakeClock(), new FakeBookSettingsStore())
            .HandleAsync(new AddTripCommand(Day, "Fake client call", 10m, 100m, 110m, "Fake Place", "Fake Start", "Fake Car"));

        var row = Assert.Single(await RowsAsync(ledger));
        Assert.Equal(LedgerAction.TripCreated, row.Action);
        Assert.Equal("TripCreated", row.EventType);
        Assert.Contains(id.ToString(), row.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Fake", row.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_trip_writes_no_audit_row()
    {
        var ledger = StoreWith(YearPeriod());
        var useCase = new AddTrip(new FakeMileageLogStore(), Masker, ledger, new FakeClock(), new FakeBookSettingsStore());

        await Assert.ThrowsAsync<ArgumentException>(() => useCase.HandleAsync(
            new AddTripCommand(Day, "  ", 10m, 0m, 10m, "X", "Y", "Z")));

        Assert.Empty(await RowsAsync(ledger));
    }

    [Fact]
    public async Task Changing_an_expense_writes_one_ExpenseChanged_row_naming_the_fields_not_the_text()
    {
        var ledger = StoreWith(YearPeriod(), new[] { new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense } });
        var category = (await ledger.GetAccountsAsync()).Single();
        var expenses = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(Day, "Fake Shop", 20m, "", PaidWith.Cash, false, null, Now);
        await expenses.AddAsync(expense);

        await new UpdateExpense(expenses, ledger, new FakeImportStore(), Masker, new FakeClock())
            .HandleAsync(new UpdateExpenseCommand(expense.Id, category.Id, "Fake secret purpose", null, null, null));

        var row = Assert.Single(await RowsAsync(ledger));
        Assert.Equal(LedgerAction.ExpenseChanged, row.Action);
        Assert.Contains(expense.Id.ToString(), row.Details, StringComparison.Ordinal);
        Assert.Contains("category", row.Details, StringComparison.Ordinal);
        Assert.Contains("purpose", row.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", row.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Fake Shop", row.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_update_that_changes_nothing_writes_no_audit_row()
    {
        var ledger = StoreWith(YearPeriod());
        var expenses = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(Day, "Fake Shop", 20m, "", PaidWith.Cash, false, null, Now);
        await expenses.AddAsync(expense);

        await new UpdateExpense(expenses, ledger, new FakeImportStore(), Masker, new FakeClock())
            .HandleAsync(new UpdateExpenseCommand(expense.Id, null, null, null, null, null));

        Assert.Empty(await RowsAsync(ledger));
    }

    [Fact]
    public async Task A_refused_expense_update_writes_no_audit_row()
    {
        var ledger = StoreWith(YearPeriod());
        var expenses = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(Day, "Fake Shop", 20m, "Fake purpose", PaidWith.Cash, false, null, Now);
        await expenses.AddAsync(expense);

        await Assert.ThrowsAsync<Domain.Ledger.LedgerRuleException>(() =>
            new UpdateExpense(expenses, ledger, new FakeImportStore(), Masker, new FakeClock())
                .HandleAsync(new UpdateExpenseCommand(expense.Id, Guid.NewGuid(), null, null, null, null)));

        Assert.Empty(await RowsAsync(ledger));
    }

    // The proof of "same save": against the real store, one call leaves the change and its row on disk together.
    [Fact]
    public async Task Against_the_real_store_the_trip_and_its_audit_row_are_saved_together()
    {
        var keys = new TestBooksKeyStore();
        Guid tripId;
        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            tripId = await new AddTrip(new EfMileageLogStore(db), Masker, new EfLedgerStore(db), new SystemClock(), new FakeBookSettingsStore())
                .HandleAsync(new AddTripCommand(Day, "Fake client call", 10m, 100m, 110m, "Fake Place", "Fake Start", "Fake Car"));
        }

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            Assert.Single(db.MileageLog.Where(t => t.Id == tripId));
            var row = Assert.Single(db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.TripCreated));
            Assert.Contains(tripId.ToString(), row.Details, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Against_the_real_store_an_expense_change_and_its_audit_row_are_saved_together()
    {
        var keys = new TestBooksKeyStore();
        Guid expenseId;
        Guid categoryId;
        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            var category = new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense };
            var expense = ExpenseRecord.Stage(Day, "Fake Shop", 20m, "", PaidWith.Cash, false, null, Now);
            db.AddRange(YearPeriod(), category, expense);
            db.SaveChanges();
            expenseId = expense.Id;
            categoryId = category.Id;
        }

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            await new UpdateExpense(new EfExpenseStore(db), new EfLedgerStore(db), new FakeImportStore(), Masker, new SystemClock())
                .HandleAsync(new UpdateExpenseCommand(expenseId, categoryId, null, null, null, null));
        }

        using (var provider = Provider(keys))
        {
            using var scope = new Scope(provider);
            var db = scope.Db;
            Assert.Equal(categoryId, db.Expenses.Single(e => e.Id == expenseId).CategoryAccountId);
            var row = Assert.Single(db.LedgerAuditRecords.Where(r => r.Action == LedgerAction.ExpenseChanged));
            Assert.Contains(expenseId.ToString(), row.Details, StringComparison.Ordinal);
        }
    }
}
