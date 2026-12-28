using Application.Interfaces;
using Domain.Enums;

namespace Application.Reconciliation;

/// <summary>One account's current reconciliation state, read back from the audit markers.</summary>
public sealed record ReconciledAccountView(
    Guid AccountId,
    string Code,
    string Name,
    DateOnly Through,
    int ClearedLines,
    decimal StatementEndingBalance,
    decimal Difference);

/// <summary>
/// BG-238/BG-243: reads the reconciliation state of every account back from the audit
/// log. Finishing writes a Reconciled marker and undoing writes a ReconciliationUndone
/// marker, both naming their account (ReconciliationMarkerText); the newest marker per
/// account wins, so an undo lifts the state and a later finish raises it again. Markers
/// that name no account (written before BG-238) are unattributable and count as not
/// reconciled — the safe direction. Read-only: nothing is written. Names come back
/// unmasked; the report that shows them masks them.
/// </summary>
public sealed class ReconciliationSummary(ILedgerStore ledger)
{
    /// <summary>Every account whose newest marker is a finish, oldest code first.</summary>
    public async Task<IReadOnlyList<ReconciledAccountView>> ReconciledAccountsAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        // The store answers newest first; the first marker seen per account is the newest.
        var rows = await ledger.GetAuditRecordsAsync(
            new[] { LedgerAction.Reconciled, LedgerAction.ReconciliationUndone }, int.MaxValue, ct);

        var latest = new Dictionary<Guid, ReconciliationMarker>();
        foreach (var row in rows)
        {
            if (ReconciliationMarkerText.TryParse(row.Details, out var marker))
                latest.TryAdd(marker.AccountId, marker);
        }

        var byId = accounts.ToDictionary(a => a.Id);
        var views = new List<ReconciledAccountView>();
        foreach (var (accountId, marker) in latest)
        {
            if (marker.Undone)
                continue;
            if (!byId.TryGetValue(accountId, out var account))
                continue;
            views.Add(new ReconciledAccountView(
                account.Id, account.Code, account.Name, marker.Through,
                marker.ClearedLines, marker.StatementEndingBalance, marker.Difference));
        }

        return views.OrderBy(v => v.Code, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// TD-104: bank and card accounts with a posted line, up to the date, that no finished
    /// reconciliation reaches. Used to warn before a lock. Names come back unmasked.
    /// </summary>
    public async Task<IReadOnlyList<(string Code, string Name)>> UnreconciledAsync(DateOnly through, CancellationToken ct = default)
    {
        var reconciled = (await ReconciledAccountsAsync(ct)).ToDictionary(v => v.AccountId, v => v.Through);
        var lastLine = (await ledger.GetLedgerLinesAsync(DateOnly.MinValue, through, ct))
            .GroupBy(l => l.AccountId)
            .ToDictionary(g => g.Key, g => g.Max(l => l.Date));
        return (await ledger.GetAccountsAsync(ct))
            .Where(a => a.Kind is AccountKind.Bank or AccountKind.CreditCard
                && lastLine.TryGetValue(a.Id, out var last)
                && !(reconciled.TryGetValue(a.Id, out var done) && done >= last))
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => (a.Code, a.Name))
            .ToList();
    }
}
