using Application.Reconciliation;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;
using TrueBalance.Tests.Ledger;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reconciliation;

/// <summary>
/// TD-069: the reconciliation worksheet lists the account's posted lines up to the statement end
/// date, the difference is statement ending balance minus the cleared sum, and finishing is
/// refused until the difference is exactly 0.00. Fake accounts, entries and amounts only.
/// </summary>
public sealed class ReconcileAccountTests
{
    private static readonly DateOnly EndDate = new(2026, 6, 30);

    /// <summary>A posted entry dated <paramref name="date"/> that moves <paramref name="amount"/>
    /// out of Fake Checking (a credit line of -amount) into Fake Expense.</summary>
    private static JournalEntry PostedOn(Period period, DateOnly date, decimal amount)
    {
        var entry = JournalEntry.CreateDraft(date, "Fake Vendor 1 purchase", period,
            Lines((Expense(), amount), (Checking(), -amount)), Now);
        entry.Post(period, Now);
        return entry;
    }

    private static async Task<InMemoryLedgerStore> StoreWithEntriesAsync(Period period, params JournalEntry[] entries)
    {
        var store = StoreWith(period);
        foreach (var entry in entries)
            await store.AddEntryAsync(entry);
        return store;
    }

    [Fact]
    public async Task Worksheet_lists_only_the_accounts_posted_lines_up_to_the_statement_end_date()
    {
        var period = YearPeriod();
        var inRange = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var afterEnd = PostedOn(period, new DateOnly(2026, 7, 2), 50m);
        // Balanced, posted, in range — but no line on Fake Checking, so it stays off the worksheet.
        var otherAccount = JournalEntry.CreateDraft(new DateOnly(2026, 6, 6), "Fake Vendor 2 sale", period,
            Lines((Expense(), 50m), (Revenue(), -50m)), Now);
        otherAccount.Post(period, Now);
        var store = await StoreWithEntriesAsync(period, inRange, afterEnd, otherAccount);

        var worksheet = await new ReconcileAccount(store, new FakeClock())
            .ListWorksheetAsync(Checking().Id, EndDate, 500m);

        Assert.Equal(Checking().Id, worksheet.AccountId);
        Assert.Equal("1000", worksheet.AccountCode);
        Assert.Equal("Fake Checking", worksheet.AccountName);
        Assert.Equal(EndDate, worksheet.StatementEndDate);
        Assert.Equal(500m, worksheet.StatementEndingBalance);
        var line = Assert.Single(worksheet.Lines);
        Assert.Equal(inRange.Id, line.EntryId);
        Assert.Equal(-100m, line.Amount);
        Assert.False(line.Cleared);
        Assert.Equal(0m, worksheet.ClearedSum);
        Assert.Equal(500m, worksheet.Difference);
    }

    [Fact]
    public async Task Difference_is_the_statement_balance_minus_the_cleared_sum_on_every_read()
    {
        var period = YearPeriod();
        var first = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var second = PostedOn(period, new DateOnly(2026, 6, 10), 25m);
        var store = await StoreWithEntriesAsync(period, first, second);
        var useCase = new ReconcileAccount(store, new FakeClock());

        var noneTicked = await useCase.ListWorksheetAsync(Checking().Id, EndDate, -125m);
        Assert.Equal(0m, noneTicked.ClearedSum);
        Assert.Equal(-125m, noneTicked.Difference);

        var oneTicked = await useCase.ListWorksheetAsync(Checking().Id, EndDate, -125m, new[] { first.Id });
        Assert.Equal(-100m, oneTicked.ClearedSum);
        Assert.Equal(-25m, oneTicked.Difference);
        Assert.Equal(2, oneTicked.Lines.Count);
        Assert.True(oneTicked.Lines.Single(l => l.EntryId == first.Id).Cleared);
        Assert.False(oneTicked.Lines.Single(l => l.EntryId == second.Id).Cleared);

        var bothTicked = await useCase.ListWorksheetAsync(Checking().Id, EndDate, -125m, new[] { first.Id, second.Id });
        Assert.Equal(-125m, bothTicked.ClearedSum);
        Assert.Equal(0m, bothTicked.Difference);
    }

    [Fact]
    public async Task Cleared_sum_is_exact_decimal_math_no_cent_drifts()
    {
        // 0.10 + 0.20 + 0.70 is exact in decimal and would not be in binary floating point.
        var period = YearPeriod();
        var a = PostedOn(period, new DateOnly(2026, 6, 1), 0.10m);
        var b = PostedOn(period, new DateOnly(2026, 6, 2), 0.20m);
        var c = PostedOn(period, new DateOnly(2026, 6, 3), 0.70m);
        var store = await StoreWithEntriesAsync(period, a, b, c);
        var useCase = new ReconcileAccount(store, new FakeClock());

        var worksheet = await useCase.ListWorksheetAsync(Checking().Id, EndDate, -1.00m, new[] { a.Id, b.Id, c.Id });

        Assert.Equal(-1.00m, worksheet.ClearedSum);
        Assert.Equal(0m, worksheet.Difference);
        var record = await useCase.HandleAsync(
            new ReconcileAccountCommand(Checking().Id, EndDate, -1.00m, new[] { a.Id, b.Id, c.Id }, "fake-user"));
        Assert.Equal(-1.00m, record.ClearedSum);
        Assert.Equal(0m, record.Difference);
    }

    [Fact]
    public async Task Finish_is_refused_while_the_difference_is_not_zero()
    {
        var period = YearPeriod();
        var first = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var second = PostedOn(period, new DateOnly(2026, 6, 10), 25m);
        var store = await StoreWithEntriesAsync(period, first, second);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            new ReconcileAccount(store, new FakeClock()).HandleAsync(
                new ReconcileAccountCommand(Checking().Id, EndDate, -100m, new[] { first.Id, second.Id }, "fake-user")));

        Assert.Contains("difference", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(store.AuditRecords);
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task Finish_is_refused_when_a_cleared_line_is_not_on_the_worksheet()
    {
        var period = YearPeriod();
        var inRange = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var afterEnd = PostedOn(period, new DateOnly(2026, 7, 2), 50m);
        var store = await StoreWithEntriesAsync(period, inRange, afterEnd);
        var useCase = new ReconcileAccount(store, new FakeClock());

        var unknown = await Assert.ThrowsAsync<LedgerRuleException>(() => useCase.HandleAsync(
            new ReconcileAccountCommand(Checking().Id, EndDate, -100m, new[] { inRange.Id, Guid.NewGuid() }, "fake-user")));
        Assert.Contains("not a posted line", unknown.Message, StringComparison.OrdinalIgnoreCase);

        var datedAfterTheStatement = await Assert.ThrowsAsync<LedgerRuleException>(() => useCase.HandleAsync(
            new ReconcileAccountCommand(Checking().Id, EndDate, -150m, new[] { inRange.Id, afterEnd.Id }, "fake-user")));
        Assert.Contains("not a posted line", datedAfterTheStatement.Message, StringComparison.OrdinalIgnoreCase);

        Assert.Empty(store.AuditRecords);
    }

    [Fact]
    public async Task Worksheet_is_refused_for_an_unknown_account()
    {
        var period = YearPeriod();
        var store = await StoreWithEntriesAsync(period, PostedOn(period, new DateOnly(2026, 6, 5), 100m));

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            new ReconcileAccount(store, new FakeClock()).ListWorksheetAsync(Guid.NewGuid(), EndDate, 0m));

        Assert.Contains("existing account", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Finish_is_refused_when_the_ending_balance_has_more_than_two_decimals()
    {
        var period = YearPeriod();
        var entry = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var store = await StoreWithEntriesAsync(period, entry);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            new ReconcileAccount(store, new FakeClock()).HandleAsync(
                new ReconcileAccountCommand(Checking().Id, EndDate, -100.005m, new[] { entry.Id }, "fake-user")));

        Assert.Contains("decimal places", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(store.AuditRecords);
    }

    [Fact]
    public async Task Finish_writes_one_audit_row_and_returns_the_record()
    {
        var period = YearPeriod();
        var first = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var second = PostedOn(period, new DateOnly(2026, 6, 10), 25m);
        var store = await StoreWithEntriesAsync(period, first, second);
        var clock = new FakeClock();

        var record = await new ReconcileAccount(store, clock).HandleAsync(
            new ReconcileAccountCommand(Checking().Id, EndDate, -125.00m, new[] { first.Id, second.Id }, "fake-user"));

        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal(Checking().Id, record.AccountId);
        Assert.Equal("1000", record.AccountCode);
        Assert.Equal("Fake Checking", record.AccountName);
        Assert.Equal(period.Id, record.PeriodId);
        Assert.Equal(period.Name, record.PeriodName);
        Assert.Equal(EndDate, record.StatementEndDate);
        Assert.Equal(-125.00m, record.StatementEndingBalance);
        Assert.Equal(-125.00m, record.ClearedSum);
        Assert.Equal(0m, record.Difference);
        Assert.Equal(2, record.ClearedEntryIds.Count);
        Assert.Contains(first.Id, record.ClearedEntryIds);
        Assert.Contains(second.Id, record.ClearedEntryIds);
        Assert.Equal(clock.UtcNow, record.FinishedAtUtc);

        var row = Assert.Single(store.AuditRecords);
        // Placeholder action until the parent adds LedgerAction.Reconciled (TD-069).
        Assert.Equal(LedgerAction.PostRefused, row.Action);
        Assert.Equal("PostRefused", row.EventType);
        Assert.Equal("fake-user", row.LocalUserId);
        Assert.Equal(period.Id, row.PeriodId);
        Assert.Null(row.JournalEntryId);
        Assert.Equal(clock.UtcNow, row.OccurredAtUtc);
        Assert.Contains("reconciliation through 2026-06-30", row.Details, StringComparison.Ordinal);
        Assert.Contains("2 cleared lines", row.Details, StringComparison.Ordinal);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task Finish_is_refused_when_the_statement_period_is_locked()
    {
        var period = YearPeriod();
        var entry = PostedOn(period, new DateOnly(2026, 6, 5), 100m);
        var store = await StoreWithEntriesAsync(period, entry);
        var clock = new FakeClock();
        period.Lock(clock.UtcNow);

        var ex = await Assert.ThrowsAsync<LedgerRuleException>(() =>
            new ReconcileAccount(store, clock).HandleAsync(
                new ReconcileAccountCommand(Checking().Id, EndDate, -100m, new[] { entry.Id }, "fake-user")));

        Assert.Contains("locked", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(store.AuditRecords);
    }
}
