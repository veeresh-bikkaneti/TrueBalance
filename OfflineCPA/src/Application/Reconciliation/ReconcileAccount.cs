using System.Globalization;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Reconciliation;

/// <summary>What finishing a reconciliation needs: the account, the statement, and the ticked lines.</summary>
public sealed record ReconcileAccountCommand(
    Guid AccountId,
    DateOnly StatementEndDate,
    decimal StatementEndingBalance,
    IReadOnlyList<Guid> ClearedEntryIds,
    string LocalUserId);

/// <summary>
/// One ledger line on the worksheet. A line is identified by its entry id: the flattened
/// ledger read carries no posting id, and an entry posts at most one line to one account.
/// </summary>
public sealed record ReconciliationLine(Guid EntryId, DateOnly Date, string Memo, decimal Amount, bool Cleared);

/// <summary>
/// The live worksheet: every posted line of the account up to the statement end date, which of
/// them are ticked as cleared, and the difference the owner is working down to 0.00.
/// </summary>
public sealed record ReconciliationWorksheet(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    DateOnly StatementEndDate,
    decimal StatementEndingBalance,
    IReadOnlyList<ReconciliationLine> Lines,
    decimal ClearedSum,
    decimal Difference);

/// <summary>
/// TD-069: reconciles one account to a bank statement's ending balance. The owner picks the
/// account, keys the statement's end date and ending balance, and ticks the posted lines the
/// statement shows as cleared. The difference (statement ending balance minus the cleared lines'
/// sum) is computed on every read, and finishing is refused until it is exactly 0.00 — all money
/// math is decimal, so no cent can drift. Finishing writes one audit row and returns the record.
/// EnsureEntryEditableAsync refuses changes to an entry dated in a reconciled period, and
/// UndoAsync marks one reconciliation undone with its own audit row and returns a confirmation.
/// </summary>
public sealed class ReconcileAccount(ILedgerStore ledger, IClock clock)
{
    // The details prefix that marks an audit row as a reconciliation finish. PostRefused is shared
    // with refused posts and deleted trips, so until the parent adds LedgerAction.Reconciled
    // (TD-069) the edit-protection check tells reconciliation rows apart by this prefix.
    private const string ReconciliationDetailsPrefix = "reconciliation through ";

    /// <summary>
    /// Lists the account's posted lines up to the statement end date with the live difference.
    /// Read-only: nothing is written and no period is opened. Posted and reversed lines both
    /// move the balance, so the worksheet lists both, exactly as the balance read counts them.
    /// </summary>
    public async Task<ReconciliationWorksheet> ListWorksheetAsync(
        Guid accountId, DateOnly statementEndDate, decimal statementEndingBalance,
        IReadOnlyList<Guid>? clearedEntryIds = null, CancellationToken ct = default)
    {
        var account = await FindAccountAsync(accountId, ct);
        Money.Validated(statementEndingBalance);
        var lines = await ListLinesAsync(accountId, statementEndDate, ct);
        var cleared = new HashSet<Guid>(clearedEntryIds ?? []);
        var rows = lines
            .Select(l => new ReconciliationLine(l.EntryId, l.Date, l.Memo, l.Amount, cleared.Contains(l.EntryId)))
            .ToList();
        var clearedSum = rows.Where(r => r.Cleared).Sum(r => r.Amount);
        return new ReconciliationWorksheet(
            account.Id, account.Code, account.Name, statementEndDate, statementEndingBalance,
            rows, clearedSum, statementEndingBalance - clearedSum);
    }

    /// <summary>
    /// Finishes the reconciliation. Refused unless every ticked line is on the worksheet and the
    /// difference is exactly 0.00. On success: one audit row, then the reconciliation record.
    /// </summary>
    /// <exception cref="LedgerRuleException">Any refusal above, or the statement period is locked.</exception>
    public async Task<ReconciliationRecord> HandleAsync(ReconcileAccountCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.LocalUserId))
            throw new LedgerRuleException("A reconciliation requires a local user id.");

        var worksheet = await ListWorksheetAsync(
            command.AccountId, command.StatementEndDate, command.StatementEndingBalance, command.ClearedEntryIds, ct);

        var onWorksheet = worksheet.Lines.Select(l => l.EntryId).ToHashSet();
        if (command.ClearedEntryIds.Any(id => !onWorksheet.Contains(id)))
            throw new LedgerRuleException("A cleared line is not a posted line on this account up to the statement end date.");

        if (worksheet.Difference != 0m)
            throw new LedgerRuleException(
                $"The difference is {Text(worksheet.Difference)}; tick lines until the difference is 0.00 before finishing.");

        // BG-150: every write use case calls the period-lock guard. Finishing writes an audit row
        // against the statement period, so a statement dated in a locked period is left untouched.
        await ledger.EnsureOpenForDateAsync(command.StatementEndDate, ct);
        var period = await ledger.FindPeriodForDateAsync(command.StatementEndDate, ct);

        var clearedIds = worksheet.Lines.Where(l => l.Cleared).Select(l => l.EntryId).ToList();
        // Structured data only — a date, a count, amounts — never a name, memo or account number.
        var details = ReconciliationDetailsPrefix +
            $"{command.StatementEndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}: " +
            $"{clearedIds.Count} cleared lines, ending balance {command.StatementEndingBalance.ToString("0.00", CultureInfo.InvariantCulture)}, difference 0.00";
        await ledger.AppendAuditAsync(LedgerAuditRecord.For(
            // Placeholder action until the parent adds LedgerAction.Reconciled (TD-069).
            LedgerAction.PostRefused, LedgerAction.PostRefused.ToEventName(),
            command.LocalUserId, clock.UtcNow, periodId: period?.Id, details: details), ct);
        await ledger.SaveChangesAsync(ct);

        return new ReconciliationRecord(
            Guid.NewGuid(), worksheet.AccountId, worksheet.AccountCode, worksheet.AccountName,
            period?.Id, period?.Name, command.StatementEndDate, command.StatementEndingBalance,
            worksheet.ClearedSum, worksheet.Difference, clearedIds, clock.UtcNow);
    }

    /// <summary>
    /// TD-069 edit protection: refuses when the entry's date falls in a period that has a finished
    /// reconciliation. ReconciliationRecord is not persisted, so the check reads the audit log: a
    /// finish leaves a PostRefused row (the placeholder until the parent adds LedgerAction.Reconciled)
    /// against the statement period, and only a row whose details carry the reconciliation prefix
    /// counts — a refused post or a deleted trip leaves the same action with its own details and
    /// does not mark a period reconciled. Read-only: nothing is written and no period is opened.
    /// </summary>
    /// <exception cref="LedgerRuleException">The entry does not exist, or its date falls in a reconciled period.</exception>
    public async Task EnsureEntryEditableAsync(Guid entryId, CancellationToken ct = default)
    {
        var entry = await ledger.FindEntryAsync(entryId, ct)
            ?? throw new LedgerRuleException("Pick an existing entry.");

        // int.MaxValue: an unpaged read, the same pattern as LedgerReads.EventLogRowsAsync.
        var rows = await ledger.GetAuditRecordsAsync(new[] { LedgerAction.PostRefused }, int.MaxValue, ct);
        var reconciledPeriodIds = rows
            .Where(IsReconciliationFinishRow)
            .Select(r => r.PeriodId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .ToHashSet();
        if (reconciledPeriodIds.Count == 0)
            return; // Nothing is reconciled, so no period covering the entry's date can be.

        var inReconciledPeriod = (await ledger.ListPeriodsAsync(ct))
            .Any(p => p.Contains(entry.Date) && reconciledPeriodIds.Contains(p.Id));
        if (inReconciledPeriod)
            throw new LedgerRuleException("This entry is in a reconciled period. Undo the reconciliation first.");
    }

    /// <summary>
    /// TD-069: undoes the reconciliation of one account through a statement end date. Writes one
    /// audit row — PeriodReopened is the placeholder until the parent adds a proper enum value —
    /// and returns the confirmation. Like every write use case the period-lock guard runs first
    /// (BG-150), so a statement dated in a locked period is left untouched.
    /// </summary>
    /// <exception cref="LedgerRuleException">No local user id, an unknown account, or the statement period is locked.</exception>
    public async Task<ReconciliationUndoRecord> UndoAsync(
        Guid accountId, DateOnly statementEndDate, string localUserId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(localUserId))
            throw new LedgerRuleException("Undoing a reconciliation requires a local user id.");

        var account = await FindAccountAsync(accountId, ct);
        await ledger.EnsureOpenForDateAsync(statementEndDate, ct);
        var period = await ledger.FindPeriodForDateAsync(statementEndDate, ct);

        // Structured data only — a date — never a name, memo or account number.
        var details = ReconciliationDetailsPrefix +
            $"{statementEndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} undone";
        await ledger.AppendAuditAsync(LedgerAuditRecord.For(
            // Placeholder action until the parent adds a proper enum value (TD-069).
            LedgerAction.PeriodReopened, LedgerAction.PeriodReopened.ToEventName(),
            localUserId, clock.UtcNow, periodId: period?.Id, details: details), ct);
        await ledger.SaveChangesAsync(ct);

        return new ReconciliationUndoRecord(
            Guid.NewGuid(), account.Id, account.Code, account.Name,
            period?.Id, period?.Name, statementEndDate, clock.UtcNow);
    }

    private static bool IsReconciliationFinishRow(LedgerAuditRecord row)
        => row.Details.StartsWith(ReconciliationDetailsPrefix, StringComparison.Ordinal);

    private async Task<Account> FindAccountAsync(Guid accountId, CancellationToken ct)
        => (await ledger.GetAccountsAsync(ct)).FirstOrDefault(a => a.Id == accountId)
            ?? throw new LedgerRuleException("Pick an existing account.");

    private async Task<IReadOnlyList<LedgerLine>> ListLinesAsync(Guid accountId, DateOnly through, CancellationToken ct)
        => (await ledger.GetLedgerLinesAsync(DateOnly.MinValue, through, ct))
            .Where(l => l.AccountId == accountId)
            .ToList();

    private static string Text(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
