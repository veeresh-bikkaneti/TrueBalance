using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>A posted line that still holds money, as a customer flow reads it: plain values, no ledger types.</summary>
public sealed record LiveMoneyLine(Guid EntryId, Guid AccountId, DateOnly Date, decimal Amount, string Memo);

/// <summary>
/// Plain-value reads over journal entries for money flows that only need a date or an amount. Callers get dates and
/// decimals back, never the entry or its postings, so the ledger types stay inside ledger namespaces.
/// </summary>
public sealed class FlowEntryReads(ILedgerStore ledger, IBookLinkStore links)
{
    /// <summary>The latest date of a posted entry linked to <paramref name="source"/> with the Origin role, or null when there is none.</summary>
    public async Task<DateOnly?> LatestPostedOriginDateAsync(string source, CancellationToken ct = default)
    {
        DateOnly? last = null;
        foreach (var link in (await links.ListAsync(ct)).Where(l => l.Source == source && l.Role == LinkRole.Origin))
        {
            var entry = await ledger.FindEntryAsync(link.EntryId, ct);
            if (entry is { Status: JournalEntryStatus.Posted } && (last is null || entry.Date > last)) last = entry.Date;
        }
        return last;
    }

    /// <summary>True when the entry exists and is still posted, so not reversed.</summary>
    public async Task<bool> IsPostedAsync(Guid entryId, CancellationToken ct = default) =>
        await ledger.FindEntryAsync(entryId, ct) is { Status: JournalEntryStatus.Posted };

    /// <summary>The ids of posted entries linked to <paramref name="source"/>, in any role. A reversed entry is left out.</summary>
    public async Task<HashSet<Guid>> LivePostedEntryIdsAsync(string source, CancellationToken ct = default)
    {
        var live = new HashSet<Guid>();
        foreach (var link in (await links.ListAsync(ct)).Where(l => l.Source == source))
            if (await ledger.FindEntryAsync(link.EntryId, ct) is { Status: JournalEntryStatus.Posted }) live.Add(link.EntryId);
        return live;
    }

    /// <summary>
    /// The SourceIds of records whose linked entry is still posted. A follow-up that was reversed drops out, so the record
    /// can be followed up again. The SourceId is the record the follow-up points at, such as the deposit it earns.
    /// </summary>
    public async Task<HashSet<Guid>> LiveSourceIdsAsync(string source, CancellationToken ct = default)
    {
        var live = new HashSet<Guid>();
        foreach (var link in (await links.ListAsync(ct)).Where(l => l.Source == source))
            if (await ledger.FindEntryAsync(link.EntryId, ct) is { Status: JournalEntryStatus.Posted }) live.Add(link.SourceId);
        return live;
    }

    /// <summary>The posted lines that still hold money: not reversed, and not a reversal entry.</summary>
    public async Task<IReadOnlyList<LiveMoneyLine>> LiveLinesAsync(CancellationToken ct = default) =>
        (await ledger.GetLedgerLinesAsync(DateOnly.MinValue, DateOnly.MaxValue, ct))
        .Where(l => l.Status == JournalEntryStatus.Posted && l.ReversesEntryId is null)
        .Select(l => new LiveMoneyLine(l.EntryId, l.AccountId, l.Date, l.Amount, l.Memo)).ToList();

    /// <summary>The sum of the entry's postings on <paramref name="accountId"/>, or 0 when the entry is not found.</summary>
    public async Task<decimal> AmountOnAccountAsync(Guid entryId, Guid accountId, CancellationToken ct = default)
    {
        var entry = await ledger.FindEntryAsync(entryId, ct);
        return entry is null ? 0m : entry.Postings.Where(p => p.AccountId == accountId).Sum(p => p.Amount);
    }
}
