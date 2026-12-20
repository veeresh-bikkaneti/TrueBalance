using Application.Interfaces;

using Domain.Entities;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>
/// The audit rows for expenses and trips. A row holds ids, a status name and field names only,
/// never a payee, purpose or other free text. Each row also carries the period the change belongs
/// to when the books have one for its date, so the event log can name it. Each call only adds the
/// row to the ledger store's unit of work: the caller's own save writes it together with the
/// change it describes.
/// </summary>
public static class ExpenseTripAudit
{
    private const string LocalUser = "local";

    public static async Task ExpenseCreatedAsync(ILedgerStore ledger, IClock clock, ExpenseRecord expense, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(expense.Date, ct);
        await AppendAsync(ledger, LedgerAction.ExpenseCreated, clock, null, period?.Id,
            $"expense {expense.Id} status {expense.Status}{FromPaper(expense.SourcePaperId ?? expense.ReceiptPaperId, "")}", ct);
    }

    public static async Task ExpenseChangedAsync(ILedgerStore ledger, IClock clock, ExpenseRecord expense, IReadOnlyList<string> fields, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(expense.Date, ct);
        await AppendAsync(ledger, LedgerAction.ExpenseChanged, clock, null, period?.Id,
            $"expense {expense.Id} changed: {string.Join(", ", fields)}", ct);
    }

    public static async Task ExpensePostedAsync(ILedgerStore ledger, IClock clock, Guid expenseId, Guid entryId, CancellationToken ct = default)
    {
        var entry = await ledger.FindEntryAsync(entryId, ct);
        await AppendAsync(ledger, LedgerAction.ExpensePosted, clock, entryId, entry?.PeriodId,
            $"expense {expenseId} posted as entry {entryId}", ct);
    }

    public static async Task TripCreatedAsync(ILedgerStore ledger, IClock clock, MileageLogEntry trip, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(trip.Date, ct);
        await AppendAsync(ledger, LedgerAction.TripCreated, clock, null, period?.Id,
            $"trip {trip.Id}{FromPaper(trip.SourcePaperId, " by hand")}", ct);
    }

    /// <summary>BG-187: audit row for a deleted trip. Ids and the date only, never free text.</summary>
    public static async Task TripDeletedAsync(ILedgerStore ledger, IClock clock, MileageLogEntry trip, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(trip.Date, ct);
        await AppendAsync(ledger, LedgerAction.PostRefused, clock, null, period?.Id,
            $"trip {trip.Id} deleted ({trip.Date:yyyy-MM-dd})", ct);
    }

    private static string FromPaper(Guid? paperId, string none) => paperId is { } id ? $" from paper {id}" : none;

    private static Task AppendAsync(ILedgerStore ledger, LedgerAction action, IClock clock, Guid? entryId, Guid? periodId, string details, CancellationToken ct)
        => ledger.AppendAuditAsync(LedgerAuditRecord.For(action, action.ToEventName(), LocalUser, clock.UtcNow, entryId, periodId, details), ct);
}
