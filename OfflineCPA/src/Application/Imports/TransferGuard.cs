using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Imports;

/// <summary>The entry that already holds a row's money, and the account whose statement put it there.</summary>
public sealed record BookedEntry(Guid EntryId, Guid OtherAccountId);

/// <summary>Money moved between two owned accounts is on both statements. It reaches the books once.</summary>
public static class TransferGuard
{
    public static async Task<(IReadOnlyList<StagedRow> Rows, IReadOnlyList<LedgerLine> Lines)> LoadAsync(
        IImportStore store, ILedgerStore ledger, CancellationToken ct = default)
    {
        var rows = new List<StagedRow>();
        foreach (var batch in await store.GetBatchesAsync(ct))
            rows.AddRange(await store.GetRowsAsync(batch.Id, ct));
        return (rows, await ledger.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct));
    }

    /// <summary>
    /// A live entry, posted from another account's row, with a line on this row's account for this amount
    /// that no posted row of this account has claimed yet.
    /// </summary>
    public static BookedEntry? FindBooked(StagedRow row, IReadOnlyList<StagedRow> rows, IReadOnlyList<LedgerLine> lines)
    {
        if (row.Status is not (StagedRowStatus.Pending or StagedRowStatus.Duplicate)) return null;
        var dead = Dead(lines);
        foreach (var other in Posted(rows)
            .Where(o => o.BankAccountId != row.BankAccountId && Near(o, row) && !dead.Contains(o.JournalEntryId!.Value))
            .OrderBy(o => Math.Abs(o.Date.DayNumber - row.Date.DayNumber)).ThenBy(o => o.Id))
        {
            var entryId = other.JournalEntryId!.Value;
            var held = lines.Count(l => l.EntryId == entryId && l.AccountId == row.BankAccountId && l.Amount == row.Amount);
            var claimed = Posted(rows).Count(o => o.JournalEntryId == entryId
                && o.BankAccountId == row.BankAccountId && o.Amount == row.Amount);
            if (held > claimed) return new BookedEntry(entryId, other.BankAccountId);
        }
        return null;
    }

    /// <summary>Refuses a post that would put one movement of money in the books twice.</summary>
    public static void EnsureFirstSide(StagedRow row, IReadOnlyCollection<Guid> categoryAccountIds,
        IReadOnlyList<StagedRow> rows, IReadOnlyList<LedgerLine> lines)
    {
        if (FindBooked(row, rows, lines) is not null)
            throw new LedgerRuleException("Already in your books from the other account. Match this row to that entry instead.");

        // The other statement's row may have been filed somewhere else first, for example to an expense.
        var dead = Dead(lines);
        var filedElsewhere = Posted(rows).Any(o => categoryAccountIds.Contains(o.BankAccountId)
            && o.Amount == -row.Amount && Near(o, row) && !dead.Contains(o.JournalEntryId!.Value)
            && !lines.Any(l => l.EntryId == o.JournalEntryId && l.AccountId == row.BankAccountId));
        if (filedElsewhere)
            throw new LedgerRuleException(
                "That account already has a posted row for this money. Reverse that entry first, or confirm these are two different payments.");
    }

    private static IEnumerable<StagedRow> Posted(IReadOnlyList<StagedRow> rows)
        => rows.Where(r => r.Status == StagedRowStatus.Posted && r.JournalEntryId is not null);

    private static bool Near(StagedRow a, StagedRow b)
        => Math.Abs(a.Date.DayNumber - b.Date.DayNumber) <= ImportReview.TransferWindowDays;

    /// <summary>Reversed entries and the entries that reverse them hold no money any more.</summary>
    private static HashSet<Guid> Dead(IReadOnlyList<LedgerLine> lines)
        => lines.Where(l => l.ReversesEntryId is not null)
            .SelectMany(l => new[] { l.EntryId, l.ReversesEntryId!.Value })
            .ToHashSet();
}

/// <summary>Marks the second side of a transfer as posted by the entry the first side made. Writes no new entry.</summary>
public sealed class MatchStagedRow(IImportStore store, ILedgerStore ledger, IClock clock)
{
    public async Task HandleAsync(Guid rowId, Guid entryId, CancellationToken ct = default)
    {
        var row = await store.FindRowAsync(rowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        // Matching is the person saying "this is that money", so neither override box applies.
        row.EnsureCanPost(allowDuplicate: true, reviewed: true);
        await ledger.EnsureOpenForDateAsync(row.Date, ct);
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        var (rows, lines) = await TransferGuard.LoadAsync(store, ledger, ct);
        var booked = TransferGuard.FindBooked(row, rows, lines);
        if (booked is null || booked.EntryId != entryId)
            throw new LedgerRuleException("That entry can't take this row. Reload and try again.");
        row.MarkPosted(entryId, booked.OtherAccountId, clock.UtcNow);
        await ledger.SaveChangesAsync(ct);
    }
}
