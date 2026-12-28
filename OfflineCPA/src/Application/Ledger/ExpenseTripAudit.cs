using System.Globalization;
using Application.Interfaces;

using Domain.Entities;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>
/// The audit rows for expenses and trips. A row holds human words built from structured
/// data only — a date, an amount, a status name, field names — never a raw id, a payee,
/// a purpose or other free text (BG-161). Each row also carries the period the change
/// belongs to when the books have one for its date, so the event log can name it. Each
/// call only adds the row to the ledger store's unit of work: the caller's own save
/// writes it together with the change it describes.
/// </summary>
public static class ExpenseTripAudit
{
    private const string LocalUser = "local";

    public static async Task ExpenseCreatedAsync(ILedgerStore ledger, IClock clock, ExpenseRecord expense, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(expense.Date, ct);
        await AppendAsync(ledger, LedgerAction.ExpenseCreated, clock, null, period?.Id,
            $"expense on {Date(expense.Date)} for {Amount(expense.Amount)} status {expense.Status}{FromPaper(expense.SourcePaperId ?? expense.ReceiptPaperId, " by hand")}", ct);
    }

    public static async Task ExpenseChangedAsync(ILedgerStore ledger, IClock clock, ExpenseRecord expense, IReadOnlyList<string> fields, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(expense.Date, ct);
        await AppendAsync(ledger, LedgerAction.ExpenseChanged, clock, null, period?.Id,
            $"expense on {Date(expense.Date)} changed: {string.Join(", ", fields)}", ct);
    }

    /// <summary>TD-055: audit row for a deleted expense. Names the entry it had posted, when there was one.</summary>
    public static async Task ExpenseDeletedAsync(ILedgerStore ledger, IClock clock, ExpenseRecord expense, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(expense.Date, ct);
        await AppendAsync(ledger, LedgerAction.ExpenseChanged, clock, expense.PostedEntryId, period?.Id,
            $"expense on {Date(expense.Date)} for {Amount(expense.Amount)} deleted", ct);
    }

    public static async Task ExpensePostedAsync(ILedgerStore ledger, IClock clock, Guid expenseId, Guid entryId, CancellationToken ct = default)
    {
        var entry = await ledger.FindEntryAsync(entryId, ct);
        await AppendAsync(ledger, LedgerAction.ExpensePosted, clock, entryId, entry?.PeriodId,
            entry is null
                ? "expense posted to the ledger"
                : $"expense posted as the entry dated {Date(entry.Date)}", ct);
    }

    public static async Task TripCreatedAsync(ILedgerStore ledger, IClock clock, MileageLogEntry trip, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(trip.Date, ct);
        await AppendAsync(ledger, LedgerAction.TripCreated, clock, null, period?.Id,
            $"trip on {Date(trip.Date)} of {Miles(trip.Miles)} miles{FromPaper(trip.SourcePaperId, " by hand")}", ct);
    }

    /// <summary>BG-146: audit row for a changed trip. The date and miles only, never free text.</summary>
    public static async Task TripChangedAsync(ILedgerStore ledger, IClock clock, MileageLogEntry trip, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(trip.Date, ct);
        await AppendAsync(ledger, LedgerAction.TripChanged, clock, null, period?.Id,
            $"trip changed: now {Date(trip.Date)}, {Miles(trip.Miles)} miles", ct);
    }

    /// <summary>Audit row for typed Schedule C answers. The part and year only, never the typed values.</summary>
    public static async Task TaxAnswersSavedAsync(ILedgerStore ledger, IClock clock, string part, int year, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(new DateOnly(year, 12, 31), ct);
        await AppendAsync(ledger, LedgerAction.TaxAnswersSaved, clock, null, period?.Id, $"Schedule C {part} answers saved for {year}", ct);
    }

    /// <summary>BG-187: audit row for a deleted trip. The date and miles only, never free text.</summary>
    public static async Task TripDeletedAsync(ILedgerStore ledger, IClock clock, MileageLogEntry trip, CancellationToken ct = default)
    {
        var period = await ledger.FindPeriodForDateAsync(trip.Date, ct);
        await AppendAsync(ledger, LedgerAction.PostRefused, clock, null, period?.Id,
            $"trip on {Date(trip.Date)} of {Miles(trip.Miles)} miles deleted", ct);
    }

    private static string FromPaper(Guid? paperId, string none) => paperId is not null ? " from an inbox paper" : none;

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Amount(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Miles(decimal miles) => miles.ToString("0.###", CultureInfo.InvariantCulture);

    private static Task AppendAsync(ILedgerStore ledger, LedgerAction action, IClock clock, Guid? entryId, Guid? periodId, string details, CancellationToken ct)
        => ledger.AppendAuditAsync(LedgerAuditRecord.For(action, action.ToEventName(), LocalUser, clock.UtcNow, entryId, periodId, details), ct);
}
