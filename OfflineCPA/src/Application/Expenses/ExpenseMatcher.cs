using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Expenses;

/// <summary>
/// The no-double-count match: same amount, date within 3 days, payee text similar.
/// Only a business-card (or bank-paid) expense can match a statement line; cash, personal card
/// and not-known never match. A staged row or a ledger entry can be claimed by one expense only.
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

    /// <summary>Finds the staged statement row this expense matches, if any. Only card/bank-paid rows match; rows another expense already claims are skipped.</summary>
    public static StagedRow? MatchStagedRow(PaidWith paidWith, decimal amount, DateOnly date, string paidTo,
        IReadOnlyList<StagedRow> rows, ISet<Guid>? claimedRowIds = null)
    {
        if (paidWith != PaidWith.BusinessCard) return null;
        return rows.FirstOrDefault(r => r.Status != StagedRowStatus.Discarded
            && (claimedRowIds is null || !claimedRowIds.Contains(r.Id))
            && AmountMatches(amount, r.Amount) && DateWithin(date, r.Date) && PayeeSimilar(paidTo, r.Description));
    }

    /// <summary>Finds the posted ledger line this expense matches, if any. Only card/bank-paid rows match; lines another expense already claims are skipped.</summary>
    public static LedgerLine? MatchLedgerLine(PaidWith paidWith, decimal amount, DateOnly date, string paidTo,
        IReadOnlyList<LedgerLine> lines, ISet<Guid>? claimedEntryIds = null)
    {
        if (paidWith != PaidWith.BusinessCard) return null;
        return lines.FirstOrDefault(l => (claimedEntryIds is null || !claimedEntryIds.Contains(l.EntryId))
            && AmountMatches(amount, l.Amount) && DateWithin(date, l.Date) && PayeeSimilar(paidTo, l.Memo));
    }

    /// <summary>Finds an expense already on file (any status, including posted) with the same amount, date window and payee.</summary>
    public static ExpenseRecord? MatchExpense(decimal amount, DateOnly date, string paidTo, IReadOnlyList<ExpenseRecord> expenses)
        => expenses.FirstOrDefault(e => e.Amount == amount && DateWithin(date, e.Date) && PayeeSimilar(paidTo, e.PaidTo));

    /// <summary>True when an expense already on file (any status, from any paper) has the same date, amount and paid to.</summary>
    public static bool MatchesExisting(decimal amount, DateOnly date, string paidTo, IReadOnlyList<ExpenseRecord> expenses)
        => MatchExpense(amount, date, paidTo, expenses) is not null;
}
