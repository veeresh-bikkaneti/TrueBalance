using Application.Charts;
using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Application.Mileage;
using Application.Reports;
using Application.Vendors;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using TrueBalance.Tests.Fakes;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Vendors;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Ledger;

/// <summary>
/// BG-141: the event log names what each row acted on. A refused post leaves a row of its own,
/// a row that carries an entry shows the entry's own date next to the action time, and expense
/// and trip rows name their period. Fake data only.
/// </summary>
public sealed class AuditLogGapTests
{
    private static readonly MaskingPiiMasker Masker = new();

    private static async Task<IReadOnlyList<LedgerAuditRecord>> RowsAsync(ILedgerStore ledger)
        => await ledger.GetAuditRecordsAsync(Enum.GetValues<LedgerAction>(), 100);

    [Fact]
    public async Task A_refused_post_in_a_locked_period_leaves_a_row_and_still_refuses()
    {
        var period = YearPeriod();
        var store = StoreWith(period);
        var clock = new FakeClock();
        var dispatcher = new DomainEventDispatcher(store);
        var id = await new CreateDraftEntry(store, clock, Masker, dispatcher)
            .HandleAsync(new CreateDraftEntryCommand(Day, "Fake Vendor 1 purchase", period.Id,
                new[] { new DraftPostingLine(Expense().Id, 40m, null), new DraftPostingLine(Checking().Id, -40m, null) },
                "fake-user"));
        period.Lock(clock.UtcNow);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            new PostEntry(store, clock, Masker, dispatcher).HandleAsync(new PostEntryCommand(id, "fake-user")));

        Assert.Contains("locked", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(JournalEntryStatus.Draft, (await store.FindEntryAsync(id))!.Status);
        var refused = Assert.Single(await RowsAsync(store), r => r.EventType == "PostRefused");
        Assert.Equal(id, refused.JournalEntryId);
        Assert.Equal(period.Id, refused.PeriodId);
        Assert.Contains("locked", refused.Details, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(await RowsAsync(store), r => r.EventType == "EntryPosted");
    }

    [Fact]
    public async Task An_unbalanced_post_leaves_a_row_naming_the_refusal_reason()
    {
        var period = YearPeriod();
        var store = StoreWith(period);
        var clock = new FakeClock();
        var dispatcher = new DomainEventDispatcher(store);
        var id = await new CreateDraftEntry(store, clock, Masker, dispatcher)
            .HandleAsync(new CreateDraftEntryCommand(Day, "Fake Vendor 1 purchase", period.Id,
                new[] { new DraftPostingLine(Expense().Id, 10m, null), new DraftPostingLine(Checking().Id, -4m, null) },
                "fake-user"));

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            new PostEntry(store, clock, Masker, dispatcher).HandleAsync(new PostEntryCommand(id, "fake-user")));

        Assert.Contains("unbalanced", ex.Message, StringComparison.OrdinalIgnoreCase);
        var refused = Assert.Single(await RowsAsync(store), r => r.EventType == "PostRefused");
        Assert.Contains("unbalanced", refused.Details, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_event_log_report_shows_the_entry_date_and_period_next_to_the_action_time()
    {
        var period = YearPeriod();
        var store = StoreWith(period);
        var clock = new FakeClock();
        var dispatcher = new DomainEventDispatcher(store);
        var id = await new CreateDraftEntry(store, clock, Masker, dispatcher)
            .HandleAsync(new CreateDraftEntryCommand(Day, "Fake Vendor 1 purchase", period.Id,
                new[] { new DraftPostingLine(Expense().Id, 40m, null), new DraftPostingLine(Checking().Id, -40m, null) },
                "fake-user"));
        await new PostEntry(store, clock, Masker, dispatcher).HandleAsync(new PostEntryCommand(id, "fake-user"));
        // A row with no entry behind it: the lock.
        period.Lock(clock.UtcNow);
        await dispatcher.DispatchAsync(period.PullEvents(), "fake-user", clock.UtcNow);
        await store.SaveChangesAsync();

        var result = await ReportFor(store).HandleAsync(new ReportQuery(ReportKind.EventLog, 2026));

        Assert.Equal(new[] { "Date", "Entry date", "Period", "Action", "Details" }, result.Report.Columns);
        var posted = Assert.Single(result.Report.Rows, r => r[3] == "Posted");
        Assert.Equal("2026-06-15", posted[1]);
        Assert.Equal(period.Name, posted[2]);
        var locked = Assert.Single(result.Report.Rows, r => r[3] == "PeriodLocked");
        Assert.Equal(string.Empty, locked[1]);
        Assert.Equal(period.Name, locked[2]);
    }

    [Fact]
    public async Task An_expense_change_row_names_its_period_and_the_report_shows_it()
    {
        var period = YearPeriod();
        var store = StoreWith(period, new[] { new Account { Code = "5000", Name = "Fake Expense", Type = AccountType.Expense } });
        var category = (await store.GetAccountsAsync()).Single();
        var expenses = new FakeExpenseStore();
        var expense = ExpenseRecord.Stage(Day, "Fake Shop", 20m, "", PaidWith.Cash, false, null, Now);
        await expenses.AddAsync(expense);

        await new UpdateExpense(expenses, store, new FakeImportStore(), Masker, new FakeClock())
            .HandleAsync(new UpdateExpenseCommand(expense.Id, category.Id, "Fake purpose", null, null, null));

        var row = Assert.Single(await RowsAsync(store));
        Assert.Equal(LedgerAction.ExpenseChanged, row.Action);
        Assert.Equal(period.Id, row.PeriodId);

        var result = await ReportFor(store).HandleAsync(new ReportQuery(ReportKind.EventLog, 2026));
        var changed = Assert.Single(result.Report.Rows, r => r[3] == "ExpenseChanged");
        Assert.Equal(period.Name, changed[2]);
        Assert.Equal(string.Empty, changed[1]);
    }

    [Fact]
    public async Task A_trip_row_names_its_period()
    {
        var period = YearPeriod();
        var store = StoreWith(period);
        var mileage = new FakeMileageLogStore();

        await new AddTrip(mileage, Masker, store, new FakeClock(), new FakeBookSettingsStore())
            .HandleAsync(new AddTripCommand(Day, "Fake client call", 10m, 100m, 110m, "Fake Place", "Fake Start", "Fake Car"));

        var row = Assert.Single(await RowsAsync(store));
        Assert.Equal(LedgerAction.TripCreated, row.Action);
        Assert.Equal(period.Id, row.PeriodId);
    }

    private static BuildReport ReportFor(InMemoryLedgerStore store)
        => new(store, new FakeImportStore(), new FakeBookSettingsStore(), new FakeTaxMapCatalog(), Masker,
            new FakeMileageLogStore(), new FakeExpenseStore(),
            new Get1099Summary(new FakeVendorStore(), store, new FakeVendorPaymentStore(), new FakeTaxMapCatalog()),
            new Fakes.FakePaperStore());

    private sealed class FakeTaxMapCatalog : ITaxMapCatalog
    {
        public TaxMap Find(string chart, int taxYear) => new(chart, taxYear, new List<string>(),
            new HashSet<string>(),
            new Dictionary<string, string>(), new Dictionary<string, string>());

        public int LatestYear(string chart) => 2026;

        public IReadOnlyList<int> YearsFor(string chart) => new[] { 2026 };

        public decimal Form1099Threshold(int taxYear) => 2000m;

        public bool TryGetForm1099Threshold(int taxYear, out decimal threshold, out string? sourceUrl)
        {
            threshold = 2000m;
            sourceUrl = null;
            return false;
        }
    }
}
