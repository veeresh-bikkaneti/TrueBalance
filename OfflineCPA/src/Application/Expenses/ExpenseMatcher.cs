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

    /// <summary>The same words as a row on file, also when that row was saved with the payee as a name token.</summary>
    public static bool SameLine(string description, StagedRow onFile, IPiiMasker? masker)
        => MatchKeyOf(description) == onFile.MatchKey
            || (masker is not null && MatchKeyOf(masker.MaskLike(description, onFile.Description)) == onFile.MatchKey);

    /// <summary>
    /// The same payee can be readable on one side and a name token on the other: import masks a name
    /// the books know, and older books masked business names too. With a masker, each side is also
    /// compared the way the other one was stored.
    /// </summary>
    public static bool PayeeSimilar(string paidTo, string candidate, IPiiMasker? masker = null)
        => Similar(paidTo, candidate)
            || (masker is not null
                && (Similar(masker.MaskLike(paidTo, candidate), candidate)
                    || Similar(paidTo, masker.MaskLike(candidate, paidTo))));

    private static bool Similar(string paidTo, string candidate)
    {
        var a = MatchKeyOf(paidTo);
        var b = MatchKeyOf(candidate);
        if (a.Length == 0 || b.Length == 0) return false;
        return a == b || a.Contains(b) || b.Contains(a);
    }

    /// <summary>
    /// The one rule for "this card line is that expense", used whichever of the two posted first.
    /// The card side carries the charge as a credit, so its sign is the opposite of the expense amount.
    /// </summary>
    public static bool SameCardCharge(ExpenseRecord expense, DateOnly date, decimal cardAmount, string payee, IPiiMasker? masker)
        => cardAmount == -expense.Amount && DateWithin(expense.Date, date) && PayeeSimilar(payee, expense.PaidTo, masker);

    public static bool AmountMatches(decimal expenseAmount, decimal candidateSigned)
        => Math.Abs(expenseAmount - Math.Abs(candidateSigned)) == 0m;

    /// <summary>A card matches by size. Debit or bank is signed and typed: money out of an asset account only.</summary>
    private static bool Holds(PaidWith paidWith, decimal amount, decimal signed, Guid accountId, IReadOnlySet<Guid>? assetAccountIds)
        => paidWith == PaidWith.DebitOrBank
            ? signed == -amount && assetAccountIds is not null && assetAccountIds.Contains(accountId)
            : AmountMatches(amount, signed);

    public static bool DateWithin(DateOnly expenseDate, DateOnly candidateDate)
        => Math.Abs((expenseDate.DayNumber - candidateDate.DayNumber)) <= DateWindowDays;

    /// <summary>Finds the staged statement row this expense matches, if any. Only card/bank-paid rows match; rows another expense already claims are skipped.</summary>
    public static StagedRow? MatchStagedRow(PaidWith paidWith, decimal amount, DateOnly date, string paidTo,
        IReadOnlyList<StagedRow> rows, ISet<Guid>? claimedRowIds = null, IPiiMasker? masker = null,
        IReadOnlySet<Guid>? assetAccountIds = null)
    {
        if (paidWith is not (PaidWith.BusinessCard or PaidWith.DebitOrBank)) return null;
        return rows.FirstOrDefault(r => r.Status != StagedRowStatus.Discarded
            && (claimedRowIds is null || !claimedRowIds.Contains(r.Id))
            && Holds(paidWith, amount, r.Amount, r.BankAccountId, assetAccountIds) && DateWithin(date, r.Date) && PayeeSimilar(paidTo, r.Description, masker));
    }

    /// <summary>Finds the posted ledger line this expense matches, if any. Only card/bank-paid rows match; lines another expense already claims are skipped.</summary>
    public static LedgerLine? MatchLedgerLine(PaidWith paidWith, decimal amount, DateOnly date, string paidTo,
        IReadOnlyList<LedgerLine> lines, ISet<Guid>? claimedEntryIds = null, IPiiMasker? masker = null,
        IReadOnlySet<Guid>? assetAccountIds = null)
    {
        if (paidWith is not (PaidWith.BusinessCard or PaidWith.DebitOrBank)) return null;
        return lines.FirstOrDefault(l => (claimedEntryIds is null || !claimedEntryIds.Contains(l.EntryId))
            && Holds(paidWith, amount, l.Amount, l.AccountId, assetAccountIds)
            && (paidWith != PaidWith.DebitOrBank || (l.Status == JournalEntryStatus.Posted && l.ReversesEntryId is null)) && DateWithin(date, l.Date) && PayeeSimilar(paidTo, l.Memo, masker));
    }

    /// <summary>Finds an expense already on file (any status, including posted) with the same amount, date window and payee.</summary>
    public static ExpenseRecord? MatchExpense(decimal amount, DateOnly date, string paidTo, IReadOnlyList<ExpenseRecord> expenses, IPiiMasker? masker = null)
        => expenses.FirstOrDefault(e => e.Amount == amount && DateWithin(date, e.Date) && PayeeSimilar(paidTo, e.PaidTo, masker));

    /// <summary>True when an expense already on file (any status, from any paper) has the same date, amount and paid to.</summary>
    public static bool MatchesExisting(decimal amount, DateOnly date, string paidTo, IReadOnlyList<ExpenseRecord> expenses, IPiiMasker? masker = null)
        => MatchExpense(amount, date, paidTo, expenses, masker) is not null;
}
