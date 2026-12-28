using Domain.Enums;

namespace Domain.Entities;

/// <summary>
/// One expense from a paper (expense report or receipt) or typed by hand.
/// Text fields are masked before they are stored. A matched expense attaches its
/// purpose and receipt to the card line already in the books and posts nothing new.
/// </summary>
public class ExpenseRecord
{
    public const int MaxText = 500;

    public Guid Id { get; private set; } = Guid.NewGuid();
    public DateOnly Date { get; private set; }
    /// <summary>Who was paid. Masked.</summary>
    public string PaidTo { get; private set; } = string.Empty;
    /// <summary>Positive amount paid.</summary>
    public decimal Amount { get; private set; }
    /// <summary>The business purpose. Masked.</summary>
    public string Purpose { get; private set; } = string.Empty;
    public PaidWith PaidWith { get; private set; }
    public bool ReceiptKept { get; private set; }
    /// <summary>The inbox paper that is the receipt, when one is attached.</summary>
    public Guid? ReceiptPaperId { get; private set; }
    /// <summary>The expense account the person picked from the chart. Never guessed from the paper.</summary>
    public Guid? CategoryAccountId { get; private set; }
    /// <summary>The account the money came out of, picked by the person (cash: an asset account; personal card: liability or equity per the person's choice). Never guessed.</summary>
    public Guid? CreditAccountId { get; private set; }
    /// <summary>The staged statement row this expense matches, when it does.</summary>
    public Guid? MatchedStagedRowId { get; private set; }
    /// <summary>The posted ledger entry this expense matches, when it does.</summary>
    public Guid? MatchedEntryId { get; private set; }
    public PersonalCardChoice? PersonalCardChoice { get; private set; }
    /// <summary>The inbox paper this expense was read from, if any.</summary>
    public Guid? SourcePaperId { get; private set; }
    public ExpenseStatus Status { get; private set; } = ExpenseStatus.NeedsDetails;
    public Guid? PostedEntryId { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    /// <summary>False in household books, which have no business purpose. A book's kind never changes, so it is stored.</summary>
    public bool PurposeRequired { get; private set; } = true;
    public InsuranceAnswer InsuranceAnswer { get; private set; }

    private ExpenseRecord()
    {
    }

    private static string Clip(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        return t.Length > MaxText ? t[..MaxText] : t;
    }

    /// <param name="maskedPaidTo">Text that has already passed the PII masker.</param>
    /// <param name="maskedPurpose">Text that has already passed the PII masker.</param>
    public static ExpenseRecord Stage(DateOnly date, string maskedPaidTo, decimal amount, string maskedPurpose,
        PaidWith paidWith, bool receiptKept, Guid? sourcePaperId, DateTime nowUtc, bool purposeRequired = true)
    {
        if (string.IsNullOrWhiteSpace(maskedPaidTo))
            throw new ArgumentException("An expense needs who was paid.");
        EnsurePositive(amount);
        var expense = new ExpenseRecord
        {
            Date = date,
            PaidTo = Clip(maskedPaidTo),
            Amount = Domain.Ledger.Money.Validated(amount),
            Purpose = Clip(maskedPurpose),
            PaidWith = paidWith,
            ReceiptKept = receiptKept,
            SourcePaperId = sourcePaperId,
            CreatedUtc = nowUtc,
            PurposeRequired = purposeRequired
        };
        expense.RecomputeStatus();
        return expense;
    }

    /// <summary>Recomputes the working status from what is known; Posted and Matched are never recomputed.</summary>
    private void RecomputeStatus()
    {
        if (Status is ExpenseStatus.Posted or ExpenseStatus.Matched) return;
        if (PaidWith == PaidWith.NotKnown) { Status = ExpenseStatus.NeedsPaidWith; return; }
        Status = PurposeRequired && string.IsNullOrWhiteSpace(Purpose) ? ExpenseStatus.NeedsDetails : ExpenseStatus.ReadyToPost;
    }

    private static void EnsurePositive(decimal amount)
    {
        if (amount <= 0m)
            throw new Domain.Ledger.LedgerRuleException("An expense amount must be greater than zero.");
    }

    /// <summary>Corrects what the paper said. The caller sees to the entry or the match that rested on the old values.</summary>
    /// <param name="maskedPaidTo">Text that has already passed the PII masker.</param>
    /// <returns>The names of the fields that really changed.</returns>
    public IReadOnlyList<string> Correct(DateOnly date, string maskedPaidTo, decimal amount)
    {
        if (date == default)
            throw new Domain.Ledger.LedgerRuleException("Choose the date you paid.");
        if (string.IsNullOrWhiteSpace(maskedPaidTo))
            throw new Domain.Ledger.LedgerRuleException("Enter who you paid.");
        EnsurePositive(amount);
        var (paidTo, validAmount) = (Clip(maskedPaidTo), Domain.Ledger.Money.Validated(amount));
        var changed = new List<string>();
        if (date != Date) changed.Add("date");
        if (paidTo != PaidTo) changed.Add("paid to");
        if (validAmount != Amount) changed.Add("amount");
        (Date, PaidTo, Amount) = (date, paidTo, validAmount);
        return changed;
    }

    /// <summary>Lets go of the matched line but keeps how it was paid and the account: the person said both, and neither changed.</summary>
    public void DropMatch()
    {
        if (Status != ExpenseStatus.Matched) return;
        (MatchedStagedRowId, MatchedEntryId, Status) = (null, null, ExpenseStatus.NeedsDetails);
        RecomputeStatus();
    }

    /// <summary>Only a posted expense is kept this way, with its entry id, so the reversal can be traced back to it.</summary>
    public void MarkDeleted()
    {
        if (Status != ExpenseStatus.Posted)
            throw new Domain.Ledger.LedgerRuleException("Only a posted expense is kept after a delete.");
        Status = ExpenseStatus.Deleted;
    }

    public void SetInsuranceAnswer(InsuranceAnswer answer) => InsuranceAnswer = answer;

    public void SetCategory(Guid accountId) => CategoryAccountId = accountId;

    public void SetCreditAccount(Guid accountId) => CreditAccountId = accountId;

    /// <summary>Drops a posted-line match, so picking the card can find the line on that card.</summary>
    public void DetachEntry()
    {
        if (MatchedEntryId is null) return;
        MatchedEntryId = null;
        Status = ExpenseStatus.NeedsDetails;
        RecomputeStatus();
    }

    /// <summary>
    /// BG-300: the statement line this expense was waiting for is gone, so nothing vouches for the card any
    /// more. The person says again how it was paid; the category and the purpose stay.
    /// </summary>
    public void ReleaseMatch()
    {
        if (Status != ExpenseStatus.Matched) return;
        (MatchedStagedRowId, MatchedEntryId, CreditAccountId) = (null, null, null);
        PaidWith = PaidWith.NotKnown;
        Status = ExpenseStatus.NeedsPaidWith;
    }

    public void SetPurpose(string maskedPurpose)
    {
        Purpose = Clip(maskedPurpose);
        RecomputeStatus();
    }

    /// <summary>Sets how the expense was paid. A different value clears the picked account: it was picked for the old way of paying. Leaving the business card un-matches a card line; never guesses.</summary>
    public void SetPaidWith(PaidWith paidWith)
    {
        if (paidWith != PaidWith)
        {
            CreditAccountId = null;
            // The match was found for the old way of paying.
            if (Status == ExpenseStatus.Matched)
                (MatchedStagedRowId, MatchedEntryId, Status) = (null, null, ExpenseStatus.NeedsDetails);
        }
        PaidWith = paidWith;
        RecomputeStatus();
    }

    /// <summary>Sets the person's own choice for a personal-card expense. A different choice clears the picked account: it was picked for the old choice.</summary>
    public void SetPersonalCardChoice(PersonalCardChoice choice)
    {
        if (choice != PersonalCardChoice)
            CreditAccountId = null;
        PersonalCardChoice = choice;
    }

    /// <summary>A card-paid expense that matches a line already in the books attaches to it instead of posting again.</summary>
    public void AttachToStagedRow(Guid stagedRowId)
    {
        MatchedStagedRowId = stagedRowId;
        Status = ExpenseStatus.Matched;
    }

    /// <summary>The posted entry covers this expense, so it no longer waits for any statement line.</summary>
    public void AttachToEntry(Guid entryId)
    {
        (MatchedStagedRowId, MatchedEntryId) = (null, entryId);
        Status = ExpenseStatus.Matched;
    }

    /// <summary>Attaching a receipt paper means a receipt is kept; nothing else ever sets kept to yes.</summary>
    public void AttachReceipt(Guid paperId)
    {
        ReceiptPaperId = paperId;
        ReceiptKept = true;
    }

    public void MarkPosted(Guid entryId) => (Status, PostedEntryId) = (ExpenseStatus.Posted, entryId);
}
