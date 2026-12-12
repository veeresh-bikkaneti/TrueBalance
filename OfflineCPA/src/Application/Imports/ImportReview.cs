using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Imports;

/// <summary>One category portion of a staged row. Amount is a positive share of the row total, not a signed posting.</summary>
public sealed record SplitLine(Guid CategoryAccountId, decimal Amount, string? Memo = null);

/// <summary>Whether the split may post. Post stays off until the lines equal the row total.</summary>
public sealed record SplitReview(decimal RowTotal, decimal LinesTotal, bool CanPost);

/// <summary>Posts one staged row as one balanced entry split across several categories. The row total is not changed.</summary>
public sealed class SplitStagedRow(IImportStore store, ILedgerStore ledger, IClock clock, IPiiMasker masker)
{
    public async Task<SplitReview> ReviewAsync(Guid rowId, IReadOnlyList<SplitLine> lines, CancellationToken ct = default)
    {
        var row = await store.FindRowAsync(rowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        lines ??= Array.Empty<SplitLine>();
        return new SplitReview(decimal.Abs(row.Amount), lines.Sum(l => l.Amount), await CanPostAsync(row, lines, ct));
    }

    public async Task<Guid> PostAsync(Guid rowId, IReadOnlyList<SplitLine> lines, bool allowDuplicate, bool reviewed,
        string localUserId, CancellationToken ct = default)
    {
        var row = await store.FindRowAsync(rowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        lines ??= Array.Empty<SplitLine>();
        if (!LinesMatch(row.Amount, lines))
            throw new LedgerRuleException("Split lines must equal the row total before this row can post.");
        if (!await CategoriesOkAsync(row, lines, ct))
            throw new LedgerRuleException("Pick an existing category account other than the bank account.");
        row.EnsureCanPost(allowDuplicate, reviewed);
        var period = await ledger.FindPeriodForDateAsync(row.Date, ct)
            ?? throw new LedgerRuleException($"No period covers {row.Date:yyyy-MM-dd}.");

        var keptTotal = row.Amount;
        var categorySign = row.Amount < 0m ? 1m : -1m;
        var postings = new List<DraftPostingLine> { new(row.BankAccountId, row.Amount, null) };
        foreach (var line in lines)
            postings.Add(new DraftPostingLine(line.CategoryAccountId, categorySign * line.Amount, LineMemo(line)));

        var memo = row.Description.Length == 0 ? "Imported statement row" : row.Description;
        var once = new SingleSaveLedger(ledger);
        var dispatcher = new DomainEventDispatcher(once);
        var entryId = await new CreateDraftEntry(once, clock, new AlreadyMasked(), dispatcher).HandleAsync(
            new CreateDraftEntryCommand(row.Date, memo, period.Id, postings, localUserId), ct);
        await new PostEntry(once, clock, dispatcher).HandleAsync(new PostEntryCommand(entryId, localUserId), ct);
        row.MarkPosted(entryId, lines[0].CategoryAccountId, clock.UtcNow);
        if (row.Amount != keptTotal)
            throw new LedgerRuleException("The row total cannot change.");
        await ledger.SaveChangesAsync(ct);
        return entryId;
    }

    private async Task<bool> CanPostAsync(StagedRow row, IReadOnlyList<SplitLine> lines, CancellationToken ct)
        => LinesMatch(row.Amount, lines) && await CategoriesOkAsync(row, lines, ct);

    private async Task<bool> CategoriesOkAsync(StagedRow row, IReadOnlyList<SplitLine> lines, CancellationToken ct)
    {
        var ids = (await ledger.GetAccountsAsync(ct)).Select(a => a.Id).ToHashSet();
        return lines.All(line => line.CategoryAccountId != row.BankAccountId && ids.Contains(line.CategoryAccountId));
    }

    /// <summary>Positive portions, at most two decimal places, that add up to the absolute row total.</summary>
    internal static bool LinesMatch(decimal rowAmount, IReadOnlyList<SplitLine> lines)
    {
        if (rowAmount == 0m || lines.Count == 0) return false;
        decimal sum = 0m;
        foreach (var line in lines)
        {
            if (line.Amount <= 0m || line.Amount != decimal.Round(line.Amount, Money.Scale)) return false;
            sum += line.Amount;
        }
        return sum == decimal.Abs(rowAmount);
    }

    private string? LineMemo(SplitLine line)
    {
        if (string.IsNullOrWhiteSpace(line.Memo)) return null;
        var masked = masker.Mask(line.Memo.Trim());
        return string.IsNullOrWhiteSpace(masked) ? null : masked;
    }
}

/// <summary>One staged row on the import review, plus a label when it pairs with another owned account.</summary>
public sealed record ImportReviewRow(StagedRow Row, Guid? SuggestedCategoryAccountId, string? Label);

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
public sealed class ImportReview(IImportStore store, ILedgerStore ledger, ImportReviewMemory? memory = null)
{
    public const string MatchedTransferLabel = "Matched transfer";
    public const int TransferWindowDays = 5;

    // Used only when the host did not hand in a shared memory.
    private readonly HashSet<(Guid Left, Guid Right)> _unmatched = new();

    public async Task<IReadOnlyList<ImportReviewRow>> ForBatchAsync(Guid batchId, CancellationToken ct = default,
        bool includeDiscarded = false)
    {
        var owned = (await ledger.GetAccountsAsync(ct)).Select(a => a.Id).ToHashSet();
        var staged = new List<StagedRow>();
        foreach (var batch in await store.GetBatchesAsync(ct))
            staged.AddRange(await store.GetRowsAsync(batch.Id, ct));
        var labels = Labels(staged, owned);

        var rows = await store.GetRowsAsync(batchId, ct, includeDiscarded);
        var result = new List<ImportReviewRow>(rows.Count);
        foreach (var row in rows)
        {
            var suggested = row.Status == StagedRowStatus.Discarded
                ? null
                : await store.LastPostedCategoryAsync(row.MatchKey, ct);
            labels.TryGetValue(row.Id, out var label);
            result.Add(new ImportReviewRow(row, suggested, label));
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

    private Dictionary<Guid, string> Labels(IReadOnlyList<StagedRow> staged, HashSet<Guid> owned)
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
        var labels = new Dictionary<Guid, string>();
        foreach (var pair in pairs)
        {
            if (used.Contains(pair.A) || used.Contains(pair.B)) continue;
            used.Add(pair.A);
            used.Add(pair.B);
            labels[pair.A] = MatchedTransferLabel;
            labels[pair.B] = MatchedTransferLabel;
        }
        return labels;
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
