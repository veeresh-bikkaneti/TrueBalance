using Application.Interfaces;
using Application.Recurring;
using Domain.Entities;
using Domain.Enums;

namespace Application.Imports;

/// <summary>One category portion of a staged row. Amount is a positive share of the row total, not a signed posting.</summary>
public sealed record SplitLine(Guid CategoryAccountId, decimal Amount, string? Memo = null);

/// <summary>Whether the split may post. Post stays off until the lines equal the row total.</summary>
public sealed record SplitReview(decimal RowTotal, decimal LinesTotal, bool CanPost);

/// <summary>One staged row on the import review, plus a label when it pairs with another owned account.</summary>
public sealed record ImportReviewRow(StagedRow Row, Guid? SuggestedCategoryAccountId, string? Label)
{
    /// <summary>The other side of a labeled transfer, so the screen can unmatch it or pick its account.</summary>
    public Guid? PairRowId { get; init; }
    public Guid? PairAccountId { get; init; }

    /// <summary>Set when the other account's statement already put this money in the books.</summary>
    public BookedEntry? Booked { get; init; }
}

/// <summary>
/// Unmatch flags and remembered split lines. One instance is shared by every request.
/// shortcut: this is process memory, not a table, until a column can be added without a migration.
/// </summary>
public sealed class ImportReviewMemory
{
    private readonly object _gate = new();
    private readonly HashSet<(Guid Left, Guid Right)> _unmatched = new();
    private readonly Dictionary<Guid, IReadOnlyList<SplitLine>> _splits = new();

    public void Unmatch(Guid rowId, Guid otherRowId)
    {
        if (rowId == otherRowId) return;
        lock (_gate) _unmatched.Add(Key(rowId, otherRowId));
    }

    public bool IsUnmatched(Guid rowId, Guid otherRowId)
    {
        lock (_gate) return _unmatched.Contains(Key(rowId, otherRowId));
    }

    public void RememberSplit(Guid rowId, IReadOnlyList<SplitLine> lines)
    {
        lock (_gate) _splits[rowId] = lines.ToArray();
    }

    public IReadOnlyList<SplitLine> SplitFor(Guid rowId)
    {
        lock (_gate) return _splits.TryGetValue(rowId, out var lines) ? lines : Array.Empty<SplitLine>();
    }

    private static (Guid Left, Guid Right) Key(Guid a, Guid b)
        => a.CompareTo(b) <= 0 ? (a, b) : (b, a);
}

/// <summary>
/// The import review list. Two staged rows on accounts the user owns, same amount, opposite sign,
/// within <see cref="TransferWindowDays"/> days, are labeled a matched transfer.
/// </summary>
public sealed class ImportReview(IImportStore store, ILedgerStore ledger, IExpenseStore expenses, ImportReviewMemory? memory = null, IPiiMasker? masker = null, IRecurringStore? recurring = null)
{
    public const string MatchedTransferLabel = "Matched transfer";
    /// <summary>BG-236: the label on a card statement line an already-posted card expense holds.</summary>
    public const string BookedExpenseLabel = "Already in your books as a posted expense";
    public const int TransferWindowDays = 5;

    // Used only when the host did not hand in a shared memory.
    private readonly HashSet<(Guid Left, Guid Right)> _unmatched = new();

    public async Task<IReadOnlyList<ImportReviewRow>> ForBatchAsync(Guid batchId, CancellationToken ct = default,
        bool includeDiscarded = false)
    {
        var owned = (await ledger.GetAccountsAsync(ct)).Select(a => a.Id).ToHashSet();
        var (staged, lines, allExpenses, links) = await TransferGuard.LoadAsync(store, ledger, expenses, ct);
        var pairs = Pairs(staged, owned);
        var accountOf = staged.ToDictionary(r => r.Id, r => r.BankAccountId);

        var rules = recurring is null ? [] : await recurring.ListRulesAsync(ct);
        var rows = await store.GetRowsAsync(batchId, ct, includeDiscarded);
        var result = new List<ImportReviewRow>(rows.Count);
        foreach (var row in rows)
        {
            var suggested = row.Status == StagedRowStatus.Discarded
                ? null
                : CategoryRules.Match(rules, row.Description, row.Amount > 0m, masker)?.CategoryAccountId
                  ?? await store.LastPostedCategoryAsync(row.MatchKey, ct);
            Guid? pair = pairs.TryGetValue(row.Id, out var other) ? other : null;
            var booked = TransferGuard.FindBooked(row, staged, lines, allExpenses, masker, links);
            // BG-236: a line an already-posted card expense holds says so in its own words.
            var label = booked is { FromExpense: true } ? BookedExpenseLabel
                : pair is null ? null : MatchedTransferLabel;
            result.Add(new ImportReviewRow(row, suggested, label)
            {
                PairRowId = pair,
                PairAccountId = pair is { } id ? accountOf[id] : null,
                Booked = booked
            });
        }
        return result;
    }

    /// <summary>Drops the matched-transfer label. The two rows stay ordinary even if they still look like a pair.</summary>
    public void Unmatch(Guid rowId, Guid otherRowId)
    {
        if (rowId == otherRowId) return;
        if (memory is not null) memory.Unmatch(rowId, otherRowId);
        else _unmatched.Add(PairKey(rowId, otherRowId));
    }

    private Dictionary<Guid, Guid> Pairs(IReadOnlyList<StagedRow> staged, HashSet<Guid> owned)
    {
        var waiting = staged.Where(Waiting).ToList();
        var pairs = new List<(int Days, Guid A, Guid B)>();
        for (var i = 0; i < waiting.Count; i++)
        {
            for (var j = i + 1; j < waiting.Count; j++)
            {
                var a = waiting[i];
                var b = waiting[j];
                if (!IsTransfer(a, b, owned) || IsUnmatched(a.Id, b.Id)) continue;
                pairs.Add((Math.Abs(a.Date.DayNumber - b.Date.DayNumber), a.Id, b.Id));
            }
        }
        pairs.Sort((x, y) =>
        {
            var byDays = x.Days.CompareTo(y.Days);
            if (byDays != 0) return byDays;
            var byA = x.A.CompareTo(y.A);
            return byA != 0 ? byA : x.B.CompareTo(y.B);
        });

        var used = new HashSet<Guid>();
        var matched = new Dictionary<Guid, Guid>();
        foreach (var pair in pairs)
        {
            if (used.Contains(pair.A) || used.Contains(pair.B)) continue;
            used.Add(pair.A);
            used.Add(pair.B);
            matched[pair.A] = pair.B;
            matched[pair.B] = pair.A;
        }
        return matched;
    }

    private bool IsUnmatched(Guid rowId, Guid otherRowId)
        => memory is not null ? memory.IsUnmatched(rowId, otherRowId) : _unmatched.Contains(PairKey(rowId, otherRowId));

    private static bool Waiting(StagedRow row)
        => row.Status is StagedRowStatus.Pending or StagedRowStatus.Duplicate;

    private static bool IsTransfer(StagedRow a, StagedRow b, HashSet<Guid> owned)
    {
        if (a.BankAccountId == b.BankAccountId) return false;
        if (!owned.Contains(a.BankAccountId) || !owned.Contains(b.BankAccountId)) return false;
        if (a.Amount == 0m || a.Amount + b.Amount != 0m) return false;
        return Math.Abs(a.Date.DayNumber - b.Date.DayNumber) <= TransferWindowDays;
    }

    private static (Guid Left, Guid Right) PairKey(Guid a, Guid b)
        => a.CompareTo(b) <= 0 ? (a, b) : (b, a);
}
