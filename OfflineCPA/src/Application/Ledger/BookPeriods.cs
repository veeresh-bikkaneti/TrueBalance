using Application.Interfaces;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>
/// Book periods are created on first need. Every path that dates an entry asks here, so no other
/// code creates periods. A stored period that covers the date wins, locked or not.
/// No new period opens on or before the end of a locked one, or a closed year could still change.
/// </summary>
public static class BookPeriods
{
    public static async Task<Period> ForDateAsync(this ILedgerStore store, DateOnly date, CancellationToken ct = default)
    {
        var period = await store.FindPeriodForDateAsync(date, ct);
        if (period is not null)
            return period;
        if (await store.FindLockedThroughAsync(ct) is { } through && date <= through)
            throw new LedgerRuleException($"The books are locked through {through:yyyy-MM-dd}. Use a later date.");
        period = Period.ForMonth(date);
        await store.AddPeriodAsync(period, ct);
        return period;
    }
}
