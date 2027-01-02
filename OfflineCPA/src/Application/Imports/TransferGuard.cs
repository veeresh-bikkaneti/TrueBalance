using Application.Expenses;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Imports;

/// <summary>The entry that already holds a row's money, and the account whose statement put it there.</summary>
public sealed record BookedEntry(Guid EntryId, Guid OtherAccountId, bool FromExpense = false);

/// <summary>Money moved between two owned accounts is on both statements. It reaches the books once.</summary>
public static class TransferGuard
{
    public static async Task<(IReadOnlyList<StagedRow> Rows, IReadOnlyList<LedgerLine> Lines, IReadOnlyList<ExpenseRecord> Expenses,
        IReadOnlyList<BookLink> Links)> LoadAsync(
        IImportStore store, ILedgerStore ledger, IExpenseStore expenses, CancellationToken ct = default)
    {
        var rows = new List<StagedRow>();
        foreach (var batch in await store.GetBatchesAsync(ct))
            rows.AddRange(await store.GetRowsAsync(batch.Id, ct));
        return (rows, await ledger.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct),
            await expenses.ListAsync(ct), await ledger.ListBookLinksAsync(ct));
    }

    /// <summary>
    /// A live entry, posted from another account's row, with a line on this row's account for this amount
    /// that no posted row of this account has claimed yet. BG-236: a posted business-card expense
    /// holds its money the same way — its entry credits the card account the expense was posted
    /// against — so a later card statement line of the same charge reads as already handled.
    /// BG-292: import masks a payee the books already know, so the expense's payee is also
    /// compared the way import would have stored it. Pass the masker or a known payee is missed.
    /// </summary>
    public static BookedEntry? FindBooked(StagedRow row, IReadOnlyList<StagedRow> rows, IReadOnlyList<LedgerLine> lines,
        IReadOnlyList<ExpenseRecord> expenses, IPiiMasker? masker = null, IReadOnlyList<BookLink>? links = null)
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

        foreach (var expense in expenses.Where(e => e.Status == ExpenseStatus.Posted
                     && e.PaidWith is PaidWith.BusinessCard or PaidWith.DebitOrBank && e.PostedEntryId is not null
                     && e.CreditAccountId == row.BankAccountId)
                     .OrderBy(e => Math.Abs(e.Date.DayNumber - row.Date.DayNumber)).ThenBy(e => e.Id))
        {
            var expenseEntryId = expense.PostedEntryId!.Value;
            if (dead.Contains(expenseEntryId)) continue;
            // One entry holds one card line, so an entry a posted row already claimed absorbs no second row.
            if (Posted(rows).Any(o => o.JournalEntryId == expenseEntryId)) continue;
            // The expense posted Dr its category and Cr the card account, so the statement line
            // that carries the same charge reads as the opposite sign of the expense amount.
            if (ExpenseMatcher.SameCardCharge(expense, row.Date, row.Amount, row.Description, masker))
                return new BookedEntry(expenseEntryId, expense.CategoryAccountId ?? row.BankAccountId, FromExpense: true);
        }

        // TD-055: an entry recorded from another screen holds its money too, and answers for one row only.
        foreach (var entryId in (links ?? []).Select(l => l.EntryId).Distinct().Where(id => !dead.Contains(id)).Order())
        {
            var held = lines.Count(l => l.EntryId == entryId && l.AccountId == row.BankAccountId && l.Amount == row.Amount
                && ExpenseMatcher.DateWithin(row.Date, l.Date));
            var claimed = Posted(rows).Count(o => o.JournalEntryId == entryId && o.BankAccountId == row.BankAccountId && o.Amount == row.Amount);
            if (held > claimed)
                return new BookedEntry(entryId, lines.FirstOrDefault(l => l.EntryId == entryId && l.AccountId != row.BankAccountId)?.AccountId
                    ?? row.BankAccountId);
        }
        return null;
    }

    /// <summary>
    /// The other order: live entries that already hold an unposted card expense, because its statement line
    /// posted first. That includes an expense matched to an unposted repeat of that line: the repeat never needs
    /// posting. One entry answers for one expense, so two equal charges need two entries. The expense list,
    /// Post and Discard all read this, so they can never disagree.
    /// </summary>
    public static IReadOnlyDictionary<Guid, Guid> FindBookedEntries(IReadOnlyList<ExpenseRecord> expenses,
        IReadOnlyList<StagedRow> rows, IReadOnlyList<LedgerLine> lines, IPiiMasker? masker = null,
        IReadOnlyList<BookLink>? links = null)
    {
        var entryOfRow = rows.Where(r => r.JournalEntryId is not null).ToDictionary(r => r.Id, r => r.JournalEntryId!.Value);
        var taken = Dead(lines);
        taken.UnionWith((links ?? []).Select(l => l.EntryId));
        foreach (var expense in expenses)
        {
            if (expense.PostedEntryId is { } posted) taken.Add(posted);
            if (expense.MatchedEntryId is { } matched) taken.Add(matched);
            if (expense.MatchedStagedRowId is { } rowId && entryOfRow.TryGetValue(rowId, out var fromRow)) taken.Add(fromRow);
        }

        var cardOfRepeat = rows.Where(r => r.Status == StagedRowStatus.Duplicate).ToDictionary(r => r.Id, r => r.BankAccountId);
        Guid? OpenOnCard(ExpenseRecord e) => e.Status switch
        {
            ExpenseStatus.Posted => null,
            ExpenseStatus.Matched => e.MatchedEntryId is null && e.MatchedStagedRowId is { } repeatId
                && cardOfRepeat.TryGetValue(repeatId, out var repeatCard) ? repeatCard : null,
            _ => e.CreditAccountId
        };

        var found = new Dictionary<Guid, Guid>();
        foreach (var expense in expenses.Where(e => e.PaidWith is PaidWith.BusinessCard or PaidWith.DebitOrBank)
            .OrderBy(e => e.Date).ThenBy(e => e.Id))
        {
            if (OpenOnCard(expense) is not { } card) continue;
            var line = lines.Where(l => l.AccountId == card && !taken.Contains(l.EntryId)
                    && ExpenseMatcher.SameCardCharge(expense, l.Date, l.Amount, l.Memo, masker))
                .OrderBy(l => Math.Abs(l.Date.DayNumber - expense.Date.DayNumber)).ThenBy(l => l.EntryId)
                .FirstOrDefault();
            if (line is null) continue;
            taken.Add(line.EntryId);
            found[expense.Id] = line.EntryId;
        }

        return found;
    }

    /// <summary>Refuses a post that would put one movement of money in the books twice.</summary>
    public static void EnsureFirstSide(StagedRow row, IReadOnlyCollection<Guid> categoryAccountIds,
        IReadOnlyList<StagedRow> rows, IReadOnlyList<LedgerLine> lines, IReadOnlyList<ExpenseRecord> expenses, IPiiMasker? masker = null,
        IReadOnlyList<BookLink>? links = null)
    {
        if (FindBooked(row, rows, lines, expenses, masker, links) is { } booked)
            throw new LedgerRuleException(booked.FromExpense
                ? "This line is already in your books as a posted expense. Match this row to that entry instead."
                : "Already in your books from the other account. Match this row to that entry instead.");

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
    internal static HashSet<Guid> Dead(IReadOnlyList<LedgerLine> lines)
        => lines.Where(l => l.ReversesEntryId is not null)
            .SelectMany(l => new[] { l.EntryId, l.ReversesEntryId!.Value })
            .ToHashSet();
}

/// <summary>Marks the second side of a transfer as posted by the entry the first side made. Writes no new entry.
/// BG-236: the same match marks a card statement line handled by an already-posted card expense.</summary>
public sealed class MatchStagedRow(IImportStore store, ILedgerStore ledger, IExpenseStore expenses, IClock clock, IPiiMasker? masker = null)
{
    public async Task HandleAsync(Guid rowId, Guid entryId, CancellationToken ct = default)
    {
        var row = await store.FindRowAsync(rowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        // Matching is the person saying "this is that money", so neither override box applies.
        row.EnsureCanPost(allowDuplicate: true, reviewed: true);
        await ledger.EnsureOpenForDateAsync(row.Date, ct);
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        var (rows, lines, allExpenses, links) = await TransferGuard.LoadAsync(store, ledger, expenses, ct);
        var booked = TransferGuard.FindBooked(row, rows, lines, allExpenses, masker, links);
        if (booked is null || booked.EntryId != entryId)
            throw new LedgerRuleException("That entry can't take this row. Reload and try again.");
        row.MarkPosted(entryId, booked.OtherAccountId, clock.UtcNow);
        await ledger.SaveChangesAsync(ct);
    }
}
