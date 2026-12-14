using Application.Ledger;
using Domain.Entities;
using Domain.Ledger;

namespace TrueBalance.Tests.Ledger;

public sealed class BookPeriodsTests
{
    private static InMemoryLedgerStore LockedThroughMarch()
    {
        var store = new InMemoryLedgerStore();
        var march = Period.ForMonth(new DateOnly(2026, 3, 1));
        march.Lock(new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc));
        store.AddPeriod(march);
        return store;
    }

    [Fact]
    public async Task No_new_month_is_opened_behind_a_locked_one()
    {
        var error = await Assert.ThrowsAsync<LedgerRuleException>(
            () => LockedThroughMarch().ForDateAsync(new DateOnly(2026, 2, 10)));
        Assert.Contains("2026-03-31", error.Message);
    }

    [Fact]
    public async Task A_month_after_the_lock_still_opens()
    {
        var period = await LockedThroughMarch().ForDateAsync(new DateOnly(2026, 4, 1));
        Assert.False(period.IsLocked);
    }
}
