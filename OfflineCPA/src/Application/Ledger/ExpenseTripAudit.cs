using Application.Interfaces;

using Domain.Entities;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>
/// The audit rows for expenses and trips. A row holds ids, a status name and field names only,
/// never a payee, purpose or other free text. Each call only adds the row to the ledger store's
/// unit of work: the caller's own save writes it together with the change it describes.
/// </summary>
public static class ExpenseTripAudit
{
    private const string LocalUser = "local";

    public static Task ExpenseCreatedAsync(ILedgerStore ledger, IClock clock, ExpenseRecord expense, CancellationToken ct = default)
        => AppendAsync(ledger, LedgerAction.ExpenseCreated, clock, null,
            $"expense {expense.Id} status {expense.Status}{FromPaper(expense.SourcePaperId ?? expense.ReceiptPaperId, "")}", ct);

    public static Task ExpenseChangedAsync(ILedgerStore ledger, IClock clock, Guid expenseId, IReadOnlyList<string> fields, CancellationToken ct = default)
        => AppendAsync(ledger, LedgerAction.ExpenseChanged, clock, null,
            $"expense {expenseId} changed: {string.Join(", ", fields)}", ct);

    public static Task ExpensePostedAsync(ILedgerStore ledger, IClock clock, Guid expenseId, Guid entryId, CancellationToken ct = default)
        => AppendAsync(ledger, LedgerAction.ExpensePosted, clock, entryId, $"expense {expenseId} posted as entry {entryId}", ct);

    public static Task TripCreatedAsync(ILedgerStore ledger, IClock clock, MileageLogEntry trip, CancellationToken ct = default)
        => AppendAsync(ledger, LedgerAction.TripCreated, clock, null, $"trip {trip.Id}{FromPaper(trip.SourcePaperId, " by hand")}", ct);

    private static string FromPaper(Guid? paperId, string none) => paperId is { } id ? $" from paper {id}" : none;

    private static Task AppendAsync(ILedgerStore ledger, LedgerAction action, IClock clock, Guid? entryId, string details, CancellationToken ct)
        => ledger.AppendAuditAsync(LedgerAuditRecord.For(action, action.ToEventName(), LocalUser, clock.UtcNow, entryId, null, details), ct);
}
