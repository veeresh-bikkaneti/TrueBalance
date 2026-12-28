using Application.Imports;
using Application.Interfaces;
using Domain.Entities;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>Posts one staged row as one balanced entry split across several categories. The row total is not changed.</summary>
public sealed class SplitStagedRow(IImportStore store, ILedgerStore ledger, IExpenseStore expenses, IClock clock, IPiiMasker masker)
{
    public async Task<SplitReview> ReviewAsync(Guid rowId, IReadOnlyList<SplitLine> lines, CancellationToken ct = default)
    {
        var row = await store.FindRowAsync(rowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        lines ??= Array.Empty<SplitLine>();
        return new SplitReview(decimal.Abs(row.Amount), lines.Sum(l => l.Amount), await CanPostAsync(row, lines, ct));
    }

    public async Task<Guid> PostAsync(Guid rowId, IReadOnlyList<SplitLine> lines, bool allowDuplicate, bool reviewed,
        string localUserId, CancellationToken ct = default, bool allowSecondTransfer = false)
    {
        var row = await store.FindRowAsync(rowId, ct)
            ?? throw new LedgerRuleException("The staged row does not exist.");
        lines ??= Array.Empty<SplitLine>();
        if (!LinesMatch(row.Amount, lines))
            throw new LedgerRuleException("Split lines must equal the row total before this row can post.");
        if (!await CategoriesOkAsync(row, lines, ct))
            throw new LedgerRuleException("Pick an existing category account other than the bank account.");
        row.EnsureCanPost(allowDuplicate, reviewed);
        if (!allowSecondTransfer)
        {
            var (rows, booked, allExpenses, links) = await TransferGuard.LoadAsync(store, ledger, expenses, ct);
            TransferGuard.EnsureFirstSide(row, lines.Select(l => l.CategoryAccountId).ToHashSet(), rows, booked, allExpenses, masker, links);
        }
        await ledger.EnsureOpenForDateAsync(row.Date, ct);
        var period = await ledger.ForDateAsync(row.Date, ct);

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
        await new PostEntry(once, clock, new AlreadyMasked(), dispatcher).HandleAsync(new PostEntryCommand(entryId, localUserId), ct);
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
