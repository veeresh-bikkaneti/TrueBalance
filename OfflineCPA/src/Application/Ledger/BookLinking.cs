using Application.Expenses;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public interface IBookLinkStore
{
    Task<IReadOnlyList<BookLink>> ListAsync(CancellationToken ct = default);
    Task AddAsync(BookLink link, CancellationToken ct = default);
    void Remove(BookLink link);
    /// <summary>Runs the work in one database transaction: posting saves on its own, and the link must not land alone.</summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct = default);
}

/// <summary>How to record money: post a new entry, or use one already in the books.</summary>
public sealed record EntryChoice(string Mode, Guid? EntryId = null);

/// <param name="SignedAmount">The money account's posting: positive is money in, negative is money out.</param>
/// <param name="RecordOnly">The record posts nothing of its own, so the other side of an existing entry is not checked.</param>
public sealed record LinkRequest(string Source, Guid SourceId, LinkRole Role, DateOnly Date, Guid MoneyAccountId,
    decimal SignedAmount, Guid OtherAccountId, string Memo, EntryChoice Entry, bool RecordOnly = false);

public sealed record LinkCandidate(Guid EntryId, DateOnly Date, string AccountName, decimal Amount, string Memo);

/// <summary>Post or link, once. The same shape as vendor payments: check, row, audit, locked periods refuse.</summary>
public sealed class BookLinking(IBookLinkStore links, ILedgerStore ledger, IExpenseStore expenses, IImportStore imports,
    IClock clock, IPiiMasker masker, IDomainEventDispatcher dispatcher)
{
    public async Task<IReadOnlyList<LinkCandidate>> Candidates(Guid moneyAccountId, decimal signedAmount, DateOnly date,
        LinkRole role = LinkRole.Origin, CancellationToken ct = default)
    {
        var window = ExpenseMatcher.DateWindowDays;
        var lines = await ledger.GetLedgerLinesAsync(date.AddDays(-window), date.AddDays(window), ct);
        var names = (await ledger.GetAccountsAsync(ct)).ToDictionary(a => a.Id, a => a.Name);
        var taken = (await links.ListAsync(ct)).Where(l => l.Role == role).Select(l => l.EntryId).ToHashSet();
        foreach (var expense in await expenses.ListAsync(ct))
        {
            if (expense.PostedEntryId is { } posted) taken.Add(posted);
            if (expense.MatchedEntryId is { } matched) taken.Add(matched);
        }
        return lines.Where(l => l.AccountId == moneyAccountId && l.Amount == signedAmount
                && l.Status == JournalEntryStatus.Posted && l.ReversesEntryId is null && !taken.Contains(l.EntryId))
            .DistinctBy(l => l.EntryId)
            .OrderBy(l => Math.Abs(l.Date.DayNumber - date.DayNumber)).ThenBy(l => l.EntryId)
            .Select(l => new LinkCandidate(l.EntryId, l.Date,
                string.Join(", ", lines.Where(o => o.EntryId == l.EntryId && o.AccountId != moneyAccountId)
                    .Select(o => names.GetValueOrDefault(o.AccountId, string.Empty)).Distinct()),
                l.Amount, l.Memo))
            .ToList();
    }

    /// <summary>
    /// Every bank line or entry that already holds this money, nearest date first. Matches are: a pending imported line of
    /// this account and amount, a posted line whose entry is still free, and any other free entry. Repeat-flagged and
    /// discarded lines never count, and neither does an entry they hold.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> PossibleMatchesAsync(Guid moneyAccountId, decimal signedAmount, DateOnly date,
        CancellationToken ct = default)
    {
        var window = ExpenseMatcher.DateWindowDays;
        var rows = await imports.GetAccountRowsAsync(moneyAccountId, date.AddDays(-window), date.AddDays(window), ct);
        var candidates = await Candidates(moneyAccountId, signedAmount, date, ct: ct);
        var freeEntries = candidates.Select(c => c.EntryId).ToHashSet();
        var rowEntries = rows.Where(r => r.JournalEntryId is not null).Select(r => r.JournalEntryId!.Value).ToHashSet();
        var matches = new List<(int Distance, Guid Id)>();
        foreach (var row in rows.Where(r => r.Amount == signedAmount))
        {
            var distance = Math.Abs(row.Date.DayNumber - date.DayNumber);
            if (row.Status == StagedRowStatus.Pending
                || (row.Status == StagedRowStatus.Posted && row.JournalEntryId is { } entry && freeEntries.Contains(entry)))
                matches.Add((distance, row.Id));
        }
        matches.AddRange(candidates.Where(c => !rowEntries.Contains(c.EntryId))
            .Select(c => (Math.Abs(c.Date.DayNumber - date.DayNumber), c.EntryId)));
        return matches.OrderBy(m => m.Distance).ThenBy(m => m.Id).Select(m => m.Id).ToList();
    }

    /// <summary>The first match nobody has confirmed as a different payment, or null.</summary>
    public async Task<Guid?> FirstMatchAsync(Guid moneyAccountId, decimal signedAmount, DateOnly date, IReadOnlySet<Guid> ignore,
        CancellationToken ct = default)
        => (await PossibleMatchesAsync(moneyAccountId, signedAmount, date, ct)).Where(id => !ignore.Contains(id))
            .Cast<Guid?>().FirstOrDefault();

    /// <summary>A match is an imported bank line or an entry. Matches are exact, so an entry's amount is the one asked for.</summary>
    public async Task<MatchedLine> DescribeMatchAsync(Guid id, decimal signedAmount, CancellationToken ct = default)
    {
        if (await imports.FindRowAsync(id, ct) is { } row) return new MatchedLine(row.Date, row.Amount, row.Description);
        var entry = (await ledger.FindEntryAsync(id, ct))!;
        return new MatchedLine(entry.Date, signedAmount, entry.Memo);
    }

    /// <summary>Notes on the new entry which bank line it was confirmed as different from. The line itself is not changed.</summary>
    public async Task NoteDifferentPaymentAsync(Guid entryId, Guid lineId, CancellationToken ct = default)
    {
        await AuditAsync(entryId, LedgerAction.BookEntryLinked, $"confirmed as a different payment from bank line {lineId}", ct);
        await ledger.SaveChangesAsync(ct);
    }

    /// <summary>Records whose entry was reversed on the Ledger screen. Those hold no money any more.</summary>
    public async Task<HashSet<Guid>> ReversedSourceIdsAsync(IEnumerable<BookLink> records, CancellationToken ct = default)
    {
        var reversed = new HashSet<Guid>();
        foreach (var link in records)
            if (await ledger.FindEntryAsync(link.EntryId, ct) is { Status: JournalEntryStatus.Reversed }) reversed.Add(link.SourceId);
        return reversed;
    }

    public Task<Guid> RecordAsync(LinkRequest request, CancellationToken ct = default) => request.Entry?.Mode switch
    {
        "new" => PostAsync(request, ct),
        "existing" => LinkAsync(request, ct),
        _ => throw new LedgerRuleException("Say how to record this: post a new entry, or use one already in your books.")
    };

    public Task<Guid> PostAsync(LinkRequest request, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var moneyIn = request.SignedAmount > 0m;
        var entryId = await new PostSimpleEntry(ledger, clock, masker, dispatcher).HandleAsync(new PostSimpleEntryCommand(
            request.Date, request.Memo, moneyIn ? request.MoneyAccountId : request.OtherAccountId,
            moneyIn ? request.OtherAccountId : request.MoneyAccountId, Math.Abs(request.SignedAmount), request.Memo, "local"), ct);
        await AddAsync(request, entryId, postedHere: true, ct);
        return entryId;
    }, ct);

    public Task<Guid> LinkAsync(LinkRequest request, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var entryId = request.Entry.EntryId ?? throw new LedgerRuleException("Pick the entry already in your books.");
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        var candidates = await Candidates(request.MoneyAccountId, request.SignedAmount, request.Date, request.Role, ct);
        var found = candidates.FirstOrDefault(c => c.EntryId == entryId)
            ?? throw new LedgerRuleException("That entry can't be used here. It needs the same account and amount, within 3 days, and not already used.");
        if (!request.RecordOnly)
        {
            var entry = (await ledger.FindEntryAsync(entryId, ct))!;
            if (entry.Postings.Any(p => p.AccountId != request.MoneyAccountId && p.AccountId != request.OtherAccountId))
                throw new LedgerRuleException(
                    $"That entry is filed under {found.AccountName}. If that is wrong, reverse it on the Ledger screen, then save this again.");
        }
        await AddAsync(request, entryId, postedHere: false, ct);
        return entryId;
    }, ct);

    /// <summary>
    /// A link is unique per record, and it stays when its entry is reversed. This drops the links of <paramref name="sourceId"/>
    /// whose entry is no longer posted, so the record can be posted again. No money is touched.
    /// </summary>
    public async Task ClearReversedLinksAsync(string source, Guid sourceId, CancellationToken ct = default)
    {
        var dead = new List<BookLink>();
        foreach (var link in (await links.ListAsync(ct)).Where(l => l.Source == source && l.SourceId == sourceId))
            if (await ledger.FindEntryAsync(link.EntryId, ct) is not { Status: JournalEntryStatus.Posted }) dead.Add(link);
        if (dead.Count == 0) return;
        foreach (var link in dead) links.Remove(link);
        await ledger.SaveChangesAsync(ct);
    }

    /// <summary>Takes a record out: reverses what it posted, once, and otherwise only removes the tie.</summary>
    public Task<bool> RemoveAsync(string source, Guid sourceId, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var all = await links.ListAsync(ct);
        var link = all.FirstOrDefault(l => l.Source == source && l.SourceId == sourceId);
        if (link is null) return false;
        if (link.Role == LinkRole.Origin && all.Any(l => l.EntryId == link.EntryId && l.Role == LinkRole.Tag))
            throw new LedgerRuleException("Another record uses this entry. Remove that one first.");
        await ledger.EnsureEntryPeriodOpenAsync(link.EntryId, ct);
        var posted = link.ReclassEntryId ?? (link.PostedHere ? link.EntryId : (Guid?)null);
        if (posted is { } id && await ledger.FindEntryAsync(id, ct) is { Status: JournalEntryStatus.Posted } entry)
            await new ReverseEntry(ledger, clock, masker, dispatcher, imports)
                .HandleAsync(new ReverseEntryCommand(id, entry.Date, "Removed from its record", "local", UnlinkingNow: true), ct);
        links.Remove(link);
        await AuditAsync(link.EntryId, LedgerAction.BookEntryUnlinked, "entry unlinked", ct);
        await ledger.SaveChangesAsync(ct);
        return true;
    }, ct);

    public Task<Guid> ChangeAsync(LinkRequest request, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        await RemoveAsync(request.Source, request.SourceId, ct);
        return await RecordAsync(request, ct);
    }, ct);

    /// <summary>
    /// Ties a record to an entry and, when an amount sits on the wrong account, posts one move to the right one.
    /// The first entry stays as it is, so statement rows still match it.
    /// </summary>
    public Task<Guid?> ReclassAsync(string source, Guid sourceId, Guid entryId, Guid fromAccountId, Guid toAccountId,
        decimal amount, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var all = await links.ListAsync(ct);
        if (all.Any(l => (l.EntryId == entryId && l.Role == LinkRole.Tag) || (l.Source == source && l.SourceId == sourceId)))
            throw new LedgerRuleException("That entry or record is already linked.");
        await ledger.EnsureEntryPeriodOpenAsync(entryId, ct);
        var entry = await ledger.FindEntryAsync(entryId, ct) ?? throw new LedgerRuleException("That entry is not in your books.");
        Guid? moveId = fromAccountId == toAccountId ? null
            : await new PostSimpleEntry(ledger, clock, masker, dispatcher).HandleAsync(new PostSimpleEntryCommand(
                entry.Date, "Insurance reimbursement", fromAccountId, toAccountId, amount, "Insurance reimbursement", "local"), ct);
        await links.AddAsync(new BookLink
        {
            Source = source, SourceId = sourceId, EntryId = entryId, ReclassEntryId = moveId,
            Role = LinkRole.Tag, CreatedUtc = clock.UtcNow
        }, ct);
        await AuditAsync(entryId, LedgerAction.BookEntryLinked, "entry linked", ct);
        await ledger.SaveChangesAsync(ct);
        return moveId;
    }, ct);

    /// <summary>
    /// Ties a record to an entry it posted or chose, for flows that post several lines (<see cref="MoneyEventPosting"/>).
    /// <paramref name="reclassEntryId"/> is the move that made the entry match the record; removing the record reverses it.
    /// </summary>
    public async Task AddRecordLinkAsync(string source, Guid sourceId, Guid entryId, bool postedHere, Guid? reclassEntryId,
        CancellationToken ct = default)
    {
        await links.AddAsync(new BookLink
        {
            Source = source, SourceId = sourceId, EntryId = entryId, ReclassEntryId = reclassEntryId,
            Role = LinkRole.Origin, PostedHere = postedHere, CreatedUtc = clock.UtcNow
        }, ct);
        await AuditAsync(entryId, LedgerAction.BookEntryLinked, "entry linked", ct);
        await ledger.SaveChangesAsync(ct);
    }

    private async Task AddAsync(LinkRequest request, Guid entryId, bool postedHere, CancellationToken ct)
    {
        await links.AddAsync(new BookLink
        {
            Source = request.Source, SourceId = request.SourceId, EntryId = entryId, Role = request.Role,
            PostedHere = postedHere, CreatedUtc = clock.UtcNow
        }, ct);
        await AuditAsync(entryId, LedgerAction.BookEntryLinked, "entry linked", ct);
        await ledger.SaveChangesAsync(ct);
    }

    private Task AuditAsync(Guid entryId, LedgerAction action, string details, CancellationToken ct)
        => ledger.AppendAuditAsync(LedgerAuditRecord.For(action, action.ToEventName(), "local", clock.UtcNow, entryId, null, details), ct);
}
