using Application.Expenses;
using Application.Imports;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>
/// Posts one <see cref="MoneyEvent"/> and ties it to its record, once. The shared poster for every guided money flow.
/// <list type="bullet">
/// <item><description>"new": the money line and the lines post as one entry. A bank line that already holds this money refuses.</description></item>
/// <item><description>"existing" and a pending bank line: the same entry is posted, and the line is marked posted with the event's category account.</description></item>
/// <item><description>"existing" and a posted entry: the money stays; only the per-account difference is posted, as a reclass.</description></item>
/// </list>
/// Each path checks the period lock, and all of them run in one transaction, so a refusal leaves nothing behind.
/// </summary>
public sealed class MoneyEventPosting(ILedgerStore ledger, IImportStore imports, IBookLinkStore links, BookLinking linking,
    IExpenseStore expenses, IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
{
    private const string LocalUser = "local";

    public Task<Guid> RecordAsync(MoneyEvent e, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        await linking.ClearReversedLinksAsync(e.Source, e.SourceId, ct);
        return e.Entry.Mode switch
        {
            "new" => await PostNewAsync(e, ct),
            "existing" => await UseExistingAsync(e, ct),
            _ => throw new LedgerRuleException("Say how to record this: post a new entry, or use one already in your books.")
        };
    }, ct);

    private async Task<Guid> PostNewAsync(MoneyEvent e, CancellationToken ct)
    {
        await ledger.EnsureOpenForDateAsync(e.Date, ct);
        if (await linking.FirstMatchAsync(e.MoneyAccountId, e.SignedAmount, e.Date, new HashSet<Guid>(), ct) is { } line)
            throw new PossibleDuplicateException($"A bank line already matches this {e.Noun}. Use that bank line instead.",
                line, await linking.DescribeMatchAsync(line, e.SignedAmount, ct));
        var entryId = await PostEntryAsync(e.Date, e, ct);
        await linking.AddRecordLinkAsync(e.Source, e.SourceId, entryId, postedHere: true, reclassEntryId: null, ct);
        return entryId;
    }

    private async Task<Guid> UseExistingAsync(MoneyEvent e, CancellationToken ct)
    {
        var id = e.Entry.EntryId ?? throw new LedgerRuleException("Pick the bank line or entry already in your books.");
        if (await imports.FindRowAsync(id, ct) is not { } row) return await UsePostedEntryAsync(e, id, ct);
        if (row.Status == StagedRowStatus.Posted && row.JournalEntryId is { } posted)
            return await UsePostedEntryAsync(e, posted, ct);
        return await UsePendingRowAsync(e, row, ct);
    }

    /// <summary>A pending bank line: post the event's entry dated like the bank line, then mark the line posted with the category account.</summary>
    private async Task<Guid> UsePendingRowAsync(MoneyEvent e, StagedRow row, CancellationToken ct)
    {
        var sameLine = row.Status == StagedRowStatus.Pending && row.BankAccountId == e.MoneyAccountId
            && row.Amount == e.SignedAmount && Math.Abs(row.Date.DayNumber - e.Date.DayNumber) <= ExpenseMatcher.DateWindowDays;
        if (!sameLine)
            throw new LedgerRuleException("That bank line can't be used here. It needs the same account and amount, within 3 days.");
        row.EnsureCanPost(allowDuplicate: false, reviewed: false);
        var (rows, bankLines, allExpenses, bookLinks) = await TransferGuard.LoadAsync(imports, ledger, expenses, ct);
        TransferGuard.EnsureFirstSide(row, e.Lines.Select(l => l.AccountId).ToHashSet(), rows, bankLines, allExpenses, masker, bookLinks);
        await ledger.EnsureOpenForDateAsync(row.Date, ct);
        var entryId = await PostEntryAsync(row.Date, e, ct);
        row.MarkPosted(entryId, e.CategoryAccountId, clock.UtcNow);
        await linking.AddRecordLinkAsync(e.Source, e.SourceId, entryId, postedHere: true, reclassEntryId: null, ct);
        return entryId;
    }

    /// <summary>A posted entry already in the books: the money stays, and only the per-account difference is posted.</summary>
    private async Task<Guid> UsePostedEntryAsync(MoneyEvent e, Guid entryId, CancellationToken ct)
    {
        var candidates = await linking.Candidates(e.MoneyAccountId, e.SignedAmount, e.Date, LinkRole.Origin, ct);
        if (candidates.All(c => c.EntryId != entryId))
            throw new LedgerRuleException("That entry can't be used here. It needs the same account and amount, within 3 days, and not already used.");
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        var entry = (await ledger.FindEntryAsync(entryId, ct))!;
        if (entry.Postings.Where(p => p.AccountId == e.MoneyAccountId).Sum(p => p.Amount) != e.SignedAmount)
            throw new LedgerRuleException($"That entry's bank amount doesn't match this {e.Noun}.");

        var wanted = e.Lines.GroupBy(l => l.AccountId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
        var held = entry.Postings.Where(p => p.AccountId != e.MoneyAccountId)
            .GroupBy(p => p.AccountId).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var difference = wanted.Keys.Union(held.Keys)
            .Select(accountId => new DraftPostingLine(accountId, wanted.GetValueOrDefault(accountId) - held.GetValueOrDefault(accountId), null))
            .Where(line => line.Amount != 0m)
            .ToList();

        Guid? reclassId = null;
        if (difference.Count > 0)
        {
            if (difference.Sum(line => line.Amount) != 0m)
                throw new LedgerRuleException("The move does not balance, so nothing was posted.");
            var period = await ledger.ForDateAsync(entry.Date, ct);
            reclassId = await new CreateDraftEntry(ledger, clock, masker, dispatcher).HandleAsync(new CreateDraftEntryCommand(
                entry.Date, $"Reclassified: {e.Memo}", period.Id, difference, LocalUser), ct);
            await new PostEntry(ledger, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(reclassId.Value, LocalUser), ct);
        }
        await linking.AddRecordLinkAsync(e.Source, e.SourceId, entryId, postedHere: false, reclassEntryId: reclassId, ct);
        return entryId;
    }

    /// <summary>Drafts and posts the money line and the lines as one entry in the period that covers the date.</summary>
    private async Task<Guid> PostEntryAsync(DateOnly date, MoneyEvent e, CancellationToken ct)
    {
        var period = await ledger.ForDateAsync(date, ct);
        var postings = new List<DraftPostingLine> { new(e.MoneyAccountId, e.SignedAmount, e.Memo) };
        postings.AddRange(e.Lines.Select(l => new DraftPostingLine(l.AccountId, l.Amount, l.Memo ?? e.Memo)));
        var entryId = await new CreateDraftEntry(ledger, clock, masker, dispatcher).HandleAsync(
            new CreateDraftEntryCommand(date, e.Memo, period.Id, postings, LocalUser), ct);
        await new PostEntry(ledger, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(entryId, LocalUser), ct);
        return entryId;
    }
}
