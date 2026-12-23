using Application.Reconciliation;
using Domain.Entities;
using Domain.Enums;
using TrueBalance.Tests.Ledger;
using static TrueBalance.Tests.Ledger.LedgerTestData;

namespace TrueBalance.Tests.Reconciliation;

/// <summary>
/// BG-238/BG-243: the reconciliation marker round-trips (the writer and the reader are one
/// place, ReconciliationMarkerText), the newest marker per account wins, markers written
/// before the account id existed stay unattributable (they read as not reconciled — the
/// safe direction), and one account's marker never leaks into another account's state.
/// </summary>
public sealed class ReconciliationSummaryTests
{
    private static readonly DateOnly Through = new(2026, 1, 31);

    [Fact]
    public void The_marker_round_trips_through_its_own_text()
    {
        var accountId = Guid.NewGuid();
        var text = ReconciliationMarkerText.Finish(Through, 13, 4070.00m, 0.00m, accountId);

        Assert.True(ReconciliationMarkerText.TryParse(text, out var marker));
        Assert.Equal(accountId, marker.AccountId);
        Assert.Equal(Through, marker.Through);
        Assert.False(marker.Undone);
        Assert.Equal(13, marker.ClearedLines);
        Assert.Equal(4070.00m, marker.StatementEndingBalance);
        Assert.Equal(0.00m, marker.Difference);
    }

    [Fact]
    public void The_undo_marker_round_trips_and_a_negative_ending_balance_parses()
    {
        var accountId = Guid.NewGuid();
        var finish = ReconciliationMarkerText.Finish(Through, 7, -260.00m, 0.00m, accountId);
        Assert.True(ReconciliationMarkerText.TryParse(finish, out var finished));
        Assert.Equal(-260.00m, finished.StatementEndingBalance);

        var undo = ReconciliationMarkerText.Undo(Through, accountId);
        Assert.True(ReconciliationMarkerText.TryParse(undo, out var undone));
        Assert.True(undone.Undone);
        Assert.Equal(accountId, undone.AccountId);
        Assert.Equal(Through, undone.Through);
    }

    [Fact]
    public void A_marker_without_an_account_is_not_a_marker()
    {
        // Written before BG-238: no account id, so no account can claim it.
        Assert.False(ReconciliationMarkerText.TryParse(
            "reconciliation through 2026-01-31: 13 cleared lines, ending balance 4070.00, difference 0.00", out _));
        Assert.False(ReconciliationMarkerText.TryParse("reconciliation through 2026-01-31 undone", out _));
        Assert.False(ReconciliationMarkerText.TryParse("Locked a fake period", out _));
        Assert.False(ReconciliationMarkerText.TryParse(null, out _));
    }

    [Fact]
    public async Task The_newest_marker_per_account_wins()
    {
        var period = YearPeriod();
        var checking = Checking();
        var store = StoreWith(period, new[] { checking });
        var clock = new FakeClock();
        var reconcile = new ReconcileAccount(store, clock);

        // Dated inside the statement period so the line is on the worksheet.
        var entry = JournalEntry.CreateDraft(new DateOnly(2026, 1, 15), "Fake memo", period,
            Lines((checking, 100m), (Revenue(), -100m)), clock.UtcNow);
        entry.Post(period, clock.UtcNow);
        await store.AddEntryAsync(entry);

        await reconcile.HandleAsync(new ReconcileAccountCommand(checking.Id, Through, 100m, new[] { entry.Id }, "local"));
        var afterFinish = await new ReconciliationSummary(store).ReconciledAccountsAsync();
        Assert.Single(afterFinish);

        // The undo happens later, as real events do; it lifts the state.
        clock.Advance(TimeSpan.FromMinutes(1));
        await reconcile.UndoAsync(checking.Id, Through, "local");
        Assert.Empty(await new ReconciliationSummary(store).ReconciledAccountsAsync());

        // A later finish raises it again.
        clock.Advance(TimeSpan.FromMinutes(1));
        await reconcile.HandleAsync(new ReconcileAccountCommand(checking.Id, Through, 100m, new[] { entry.Id }, "local"));
        Assert.Single(await new ReconciliationSummary(store).ReconciledAccountsAsync());
    }

    [Fact]
    public async Task One_accounts_marker_never_leaks_into_another_accounts_state()
    {
        var period = YearPeriod();
        var checking = Checking();
        var payable = Payable();
        var store = StoreWith(period, new[] { checking, payable });
        var clock = new FakeClock();

        // Dated inside the statement period so the line is on the worksheet.
        var entry = JournalEntry.CreateDraft(new DateOnly(2026, 1, 15), "Fake memo", period,
            Lines((checking, 100m), (Revenue(), -100m)), clock.UtcNow);
        entry.Post(period, clock.UtcNow);
        await store.AddEntryAsync(entry);

        await new ReconcileAccount(store, clock).HandleAsync(
            new ReconcileAccountCommand(checking.Id, Through, 100m, new[] { entry.Id }, "local"));

        var views = await new ReconciliationSummary(store).ReconciledAccountsAsync();
        var view = Assert.Single(views);
        Assert.Equal(checking.Id, view.AccountId);
        Assert.Equal("1000", view.Code);
        Assert.Equal(Through, view.Through);
        Assert.Equal(1, view.ClearedLines);
        Assert.Equal(100m, view.StatementEndingBalance);
        Assert.Equal(0m, view.Difference);
    }

    [Fact]
    public async Task A_marker_for_an_account_that_is_not_on_the_chart_is_ignored()
    {
        var period = YearPeriod();
        var store = StoreWith(period, new[] { Checking() });
        var stranger = Guid.NewGuid();
        await store.AppendAuditAsync(LedgerAuditRecord.For(LedgerAction.Reconciled, "Reconciled", "local",
            new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc),
            details: ReconciliationMarkerText.Finish(Through, 1, 10m, 0m, stranger)));
        await store.SaveChangesAsync();

        Assert.Empty(await new ReconciliationSummary(store).ReconciledAccountsAsync());
    }
}
