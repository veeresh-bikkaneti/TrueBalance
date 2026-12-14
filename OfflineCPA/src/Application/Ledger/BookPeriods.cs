using Application.Interfaces;
using Domain.Entities;

namespace Application.Ledger;

/// <summary>
/// Book periods are created on first need. Every path that dates an entry asks here, so no other
/// code creates periods. A stored period that covers the date wins, locked or not.
/// </summary>
public static class BookPeriods
{
    public static async Task<Period> ForDateAsync(this ILedgerStore store, DateOnly date, CancellationToken ct = default)
    {
        var period = await store.FindPeriodForDateAsync(date, ct);
        if (period is not null)
            return period;
        period = Period.ForMonth(date);
        await store.AddPeriodAsync(period, ct);
        return period;
    }
}
