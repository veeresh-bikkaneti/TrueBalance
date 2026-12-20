using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

public sealed record OpeningBalanceLine(Guid AccountId, decimal Amount);

public sealed record PostOpeningBalancesCommand(IReadOnlyList<OpeningBalanceLine> Lines, string LocalUserId);

public sealed record OpeningBalancePosted(Guid EntryId, DateOnly EntryDate, Guid? ReversedEntryId);

/// <summary>
/// Posts one opening entry dated the day before the books start.
/// A second run reverses the earlier opening entry first, then posts the new one.
/// </summary>
public sealed class PostOpeningBalances(
    ILedgerStore store,
    IBookSettingsStore settings,
    IClock clock,
    IPiiMasker masker,
    IDomainEventDispatcher dispatcher)
{
    internal const string Reference = "OB";
    private const string Memo = "Opening balances";
    private const string ReversalReason = "Opening balances replaced.";

    /// <summary>
    /// Equity offset already in the chart seed. Household and sole proprietor use 3000.
    /// An S corporation uses 3100 (Retained Earnings), not 3000 Capital Stock.
    /// </summary>
    internal static string? EquityCodeFor(string chart) => chart.Trim().ToLowerInvariant() switch
    {
        "household" => "3000",
        "sole-proprietor" => "3000",
        "s-corporation" => "3100",
        _ => null
    };

    public async Task<OpeningBalancePosted> HandleAsync(PostOpeningBalancesCommand command, CancellationToken ct = default)
    {
        var books = await settings.GetAsync(ct)
            ?? throw new LedgerRuleException("These books are not set up yet.");

        // BG-178: opening balances move the balance sheet, so they refuse once any year
        // is locked — not just when the specific opening-date period happens to be locked.
        await store.EnsureNoYearLockedAsync(ct);

        var code = EquityCodeFor(books.Chart)
            ?? throw new LedgerRuleException("These books have no opening equity account for this chart.");
        var accounts = await store.GetAccountsAsync(ct);
        var equity = accounts.FirstOrDefault(a => string.Equals(a.Code, code, StringComparison.Ordinal))
            ?? throw new LedgerRuleException($"Account {code} is not in this chart.");

        // Books start on January 1 of the saved tax year. The opening entry is the day before,
        // and ForDateAsync creates that month's period if the books do not have it yet.
        var entryDate = EntryDateFor(books.TaxYear);
        await store.EnsureOpenForDateAsync(entryDate, ct);
        var period = await store.ForDateAsync(entryDate, ct);

        var drafts = LinesFor(command.Lines, accounts, equity);
        var reference = masker.Mask(Reference);
        var reversedId = await ReverseEarlierAsync(entryDate, reference, command.LocalUserId, ct);

        var create = new CreateDraftEntry(store, clock, masker, dispatcher);
        var entryId = await create.HandleAsync(
            new CreateDraftEntryCommand(entryDate, Memo, period.Id, drafts, command.LocalUserId, Reference), ct);
        await new PostEntry(store, clock, masker, dispatcher).HandleAsync(new PostEntryCommand(entryId, command.LocalUserId), ct);
        return new OpeningBalancePosted(entryId, entryDate, reversedId);
    }

    /// <summary>
    /// Checks the set before any write. An unbalanced set, a missing account, or a line that is
    /// not an asset, a liability, or the opening equity account posts nothing.
    /// </summary>
    private static List<DraftPostingLine> LinesFor(IReadOnlyList<OpeningBalanceLine>? lines, IReadOnlyList<Account> accounts, Account equity)
    {
        if (lines is null || lines.Count == 0)
            throw new LedgerRuleException("Opening balances need at least one line.");

        var byId = accounts.ToDictionary(a => a.Id);
        var seen = new HashSet<Guid>();
        var drafts = new List<DraftPostingLine>(lines.Count);
        decimal sum = 0m;
        foreach (var line in lines)
        {
            if (!byId.TryGetValue(line.AccountId, out var account))
                throw new LedgerRuleException("That account is not in the chart.");
            if (!seen.Add(line.AccountId))
                throw new LedgerRuleException("Each account is on the opening entry once.");
            Money.Validated(line.Amount);
            if (line.Amount == 0m)
                throw new LedgerRuleException("A posting amount cannot be zero.");
            if (account.Id != equity.Id && account.Type is not (AccountType.Asset or AccountType.Liability))
                throw new LedgerRuleException("Opening balances only use asset and liability accounts, plus the opening equity account.");

            sum += line.Amount;
            drafts.Add(new DraftPostingLine(line.AccountId, line.Amount, null));
        }

        if (sum != 0m)
            throw new LedgerRuleException($"Opening balances are unbalanced by {sum:0.00}; debits and credits must sum to zero.");
        if (!seen.Contains(equity.Id))
            throw new LedgerRuleException("Opening balances post against the opening equity account.");
        return drafts;
    }

    /// <summary>The figures on the live opening entry, so the screen can show them before posting again.</summary>
    public async Task<IReadOnlyList<OpeningBalanceLine>> CurrentAsync(CancellationToken ct = default)
    {
        var books = await settings.GetAsync(ct);
        if (books is null)
            return Array.Empty<OpeningBalanceLine>();

        var live = await LiveEntriesAsync(EntryDateFor(books.TaxYear), masker.Mask(Reference), ct);
        return live.SelectMany(e => e.Postings).Select(p => new OpeningBalanceLine(p.AccountId, p.Amount)).ToList();
    }

    private static DateOnly EntryDateFor(int taxYear) => new DateOnly(taxYear, 1, 1).AddDays(-1);

    /// <summary>A replaced opening entry has status Reversed, and its reversal points back at it. Neither is live.</summary>
    private async Task<List<JournalEntry>> LiveEntriesAsync(DateOnly entryDate, string reference, CancellationToken ct)
    {
        var live = new List<JournalEntry>();
        var onDay = await store.GetLedgerLinesAsync(entryDate, entryDate, ct);
        foreach (var id in onDay.Select(l => l.EntryId).Distinct())
        {
            var entry = await store.FindEntryAsync(id, ct);
            if (entry is { Status: JournalEntryStatus.Posted, ReversesEntryId: null } && entry.Reference == reference)
                live.Add(entry);
        }

        return live;
    }

    private async Task<Guid?> ReverseEarlierAsync(DateOnly entryDate, string reference, string localUserId, CancellationToken ct)
    {
        Guid? reversedId = null;
        var reverse = new ReverseEntry(store, clock, masker, dispatcher);
        foreach (var entry in await LiveEntriesAsync(entryDate, reference, ct))
        {
            await reverse.HandleAsync(new ReverseEntryCommand(entry.Id, entryDate, ReversalReason, localUserId), ct);
            reversedId = entry.Id;
        }

        return reversedId;
    }
}
