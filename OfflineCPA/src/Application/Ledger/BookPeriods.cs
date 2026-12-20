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
    public static async Task EnsureOpenForDateAsync(this ILedgerStore store, DateOnly date, CancellationToken ct = default)
    {
        var period = await store.FindPeriodForDateAsync(date, ct);
        if (period is not null)
        {
            EnsurePeriodOpen(period);
            return;
        }
        if (await store.FindLockedThroughAsync(ct) is { } through && date <= through)
            throw new LedgerRuleException($"The books are locked through {through:yyyy-MM-dd}. Use a later date.");
    }

    public static async Task EnsurePeriodOpenAsync(this ILedgerStore store, Guid periodId, CancellationToken ct = default)
    {
        var period = await store.FindPeriodAsync(periodId, ct)
            ?? throw new LedgerRuleException($"Period {periodId} does not exist.");
        EnsurePeriodOpen(period);
    }

    public static async Task EnsureEntryPeriodOpenAsync(this ILedgerStore store, Guid entryId, CancellationToken ct = default)
    {
        var entry = await store.FindEntryAsync(entryId, ct);
        if (entry is not null && await store.FindPeriodAsync(entry.PeriodId, ct) is { } period)
            EnsurePeriodOpen(period);
    }

    public static void EnsurePeriodOpen(Period period)
    {
        if (period.IsLocked)
            throw new LedgerRuleException($"Period '{period.Name}' is locked; reopen the period before making changes.");
    }

    /// <summary>
    /// BG-177/BG-178: some writes move a locked year even when their own date is not in
    /// a locked period — paper Add stages rows, opening balances move the balance sheet.
    /// This guard refuses when any year is locked at all.
    /// </summary>
    public static async Task EnsureNoYearLockedAsync(this ILedgerStore store, CancellationToken ct = default)
    {
        if (await store.FindLockedThroughAsync(ct) is { } through)
            throw new LedgerRuleException($"The books are locked through {through:yyyy-MM-dd}. Unlock the books first.");
    }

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
