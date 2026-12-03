using Application.Interfaces;
using Domain.Entities;

namespace Application.Expenses;

/// <summary>
/// The no-double-count match: same amount, date within 3 days, payee text similar.
/// Used against staged statement rows and posted ledger lines, and against other expense records.
/// </summary>
public static class ExpenseMatcher
{
    public const int DateWindowDays = 3;

    public static string MatchKeyOf(string text)
        => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    public static bool PayeeSimilar(string paidTo, string candidate)
    {
        var a = MatchKeyOf(paidTo);
        var b = MatchKeyOf(candidate);
        if (a.Length == 0 || b.Length == 0) return false;
        return a == b || a.Contains(b) || b.Contains(a);
    }

    public static bool AmountMatches(decimal expenseAmount, decimal candidateSigned)
        => Math.Abs(expenseAmount - Math.Abs(candidateSigned)) == 0m;

    public static bool DateWithin(DateOnly expenseDate, DateOnly candidateDate)
        => Math.Abs((expenseDate.DayNumber - candidateDate.DayNumber)) <= DateWindowDays;

    /// <summary>Finds the staged statement row this expense matches, if any.</summary>
    public static StagedRow? MatchStagedRow(decimal amount, DateOnly date, string paidTo, IReadOnlyList<StagedRow> rows)
        => rows.FirstOrDefault(r => r.Status != Domain.Enums.StagedRowStatus.Discarded
            && AmountMatches(amount, r.Amount) && DateWithin(date, r.Date) && PayeeSimilar(paidTo, r.Description));

    /// <summary>Finds the posted ledger line this expense matches, if any.</summary>
    public static LedgerLine? MatchLedgerLine(decimal amount, DateOnly date, string paidTo, IReadOnlyList<LedgerLine> lines)
        => lines.FirstOrDefault(l => AmountMatches(amount, l.Amount) && DateWithin(date, l.Date) && PayeeSimilar(paidTo, l.Memo));

    public static ExpenseRecord? MatchExpense(decimal amount, DateOnly date, string paidTo, IReadOnlyList<ExpenseRecord> expenses)
        => expenses.FirstOrDefault(e => e.Status != Domain.Enums.ExpenseStatus.Posted
            && e.Amount == amount && DateWithin(date, e.Date) && PayeeSimilar(paidTo, e.PaidTo));
}
