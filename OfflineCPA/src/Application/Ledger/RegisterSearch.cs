using Application.Interfaces;

namespace Application.Ledger;

public sealed record RegisterLine(
    DateOnly Date,
    string? Reference,
    string Memo,
    decimal? Debit,
    decimal? Credit,
    decimal Balance,
    Guid EntryId,
    Guid? ReversesEntryId,
    DateTime? PostedAtUtc);

public sealed record AccountRegister(Guid AccountId, decimal OpeningBalance, IReadOnlyList<RegisterLine> Rows);

public sealed record JournalSearch(DateOnly? From, DateOnly? To, decimal? Amount, string? Memo, string? Reference,
    string? Text = null, Guid? AccountId = null);

public sealed record EntrySearchLine(Guid AccountId, decimal? Debit, decimal? Credit);

public sealed record EntrySearchHit(
    Guid EntryId,
    DateOnly Date,
    string? Reference,
    string Memo,
    Guid? ReversesEntryId,
    IReadOnlyList<EntrySearchLine> Lines);

/// <summary>One account's posted lines, with a running balance that starts from the lines before the range.</summary>
public sealed class GetAccountRegister
{
    private readonly ILedgerStore _store;

    public GetAccountRegister(ILedgerStore store) => _store = store;

    public async Task<AccountRegister?> HandleAsync(Guid accountId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var accounts = await _store.GetAccountsAsync(ct);
        if (accounts.All(a => a.Id != accountId))
            return null;

        var lines = await PostedLinesAsync(_store, ct);
        return Build(accountId, from, to, lines);
    }

    internal static AccountRegister Build(Guid accountId, DateOnly? from, DateOnly? to, IReadOnlyList<LedgerLine> lines)
    {
        // BG-188: posting order is date, then the order the entries were created (CreatedAtUtc),
        // then the entry id as a final tiebreaker. EntryId alone is a random GUID, so same-date
        // entries ordered by it alone produced wrong intermediate balances.
        var mine = lines
            .Where(l => l.AccountId == accountId)
            .OrderBy(l => l.Date)
            .ThenBy(l => l.CreatedAtUtc)
            .ThenBy(l => l.EntryId)
            .ToList();

        // Every posted line before the range is the account balance at the start. No start date means that balance is zero.
        var opening = from is DateOnly start
            ? mine.Where(l => l.Date < start).Sum(l => l.Amount)
            : 0m;

        var balance = opening;
        var rows = new List<RegisterLine>();
        foreach (var line in mine)
        {
            if (line.Date < from)
                continue;
            if (line.Date > to)
                continue;

            balance += line.Amount;
            rows.Add(new RegisterLine(
                line.Date,
                line.Reference,
                line.Memo,
                line.Amount > 0m ? line.Amount : null,
                line.Amount < 0m ? -line.Amount : null,
                balance,
                line.EntryId,
                line.ReversesEntryId,
                line.PostedAtUtc));
        }

        return new AccountRegister(accountId, opening, rows);
    }

    private static Task<IReadOnlyList<LedgerLine>> PostedLinesAsync(ILedgerStore store, CancellationToken ct)
        => store.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct);
}

/// <summary>Posted and reversed entries filtered by date, amount, account, memo, and JournalEntries.Reference.</summary>
public sealed class SearchJournalEntries
{
    private readonly ILedgerStore _store;

    public SearchJournalEntries(ILedgerStore store) => _store = store;

    public async Task<IReadOnlyList<EntrySearchHit>> HandleAsync(JournalSearch query, CancellationToken ct = default)
    {
        var lines = await _store.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct);
        var memo = BlankToNull(query.Memo);
        var reference = BlankToNull(query.Reference);
        var text = BlankToNull(query.Text);

        return lines
            .GroupBy(l => l.EntryId)
            .Select(g => g.OrderBy(l => l.AccountId).ToList())
            .Where(g => InRange(g[0].Date, query.From, query.To))
            .Where(g => memo is null || g[0].Memo.Contains(memo, StringComparison.OrdinalIgnoreCase))
            .Where(g => reference is null || (g[0].Reference?.Contains(reference, StringComparison.OrdinalIgnoreCase) ?? false))
            .Where(g => text is null || g[0].Memo.Contains(text, StringComparison.OrdinalIgnoreCase)
                || (g[0].Reference?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
            .Where(g => query.Amount is not decimal amount || g.Any(l => l.Amount == amount || l.Amount == -amount))
            .Where(g => query.AccountId is not Guid account || g.Any(l => l.AccountId == account))
            .OrderBy(g => g[0].Date)
            .ThenBy(g => g[0].EntryId)
            .Select(ToHit)
            .ToList();
    }

    private static EntrySearchHit ToHit(List<LedgerLine> lines)
    {
        var head = lines[0];
        return new EntrySearchHit(
            head.EntryId,
            head.Date,
            head.Reference,
            head.Memo,
            head.ReversesEntryId,
            lines.Select(l => new EntrySearchLine(
                l.AccountId,
                l.Amount > 0m ? l.Amount : null,
                l.Amount < 0m ? -l.Amount : null)).ToList());
    }

    private static bool InRange(DateOnly date, DateOnly? from, DateOnly? to)
        => (from is null || date >= from) && (to is null || date <= to);

    private static string? BlankToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
