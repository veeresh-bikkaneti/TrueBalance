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
        PaidWith paidWith, bool receiptKept, Guid? sourcePaperId, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(maskedPaidTo))
            throw new ArgumentException("An expense needs who was paid.", nameof(maskedPaidTo));
        return new ExpenseRecord
        {
            Date = date,
            PaidTo = Clip(maskedPaidTo),
            Amount = Domain.Ledger.Money.Validated(amount, nameof(amount)),
            Purpose = Clip(maskedPurpose),
            PaidWith = paidWith,
            ReceiptKept = receiptKept,
            SourcePaperId = sourcePaperId,
            Status = string.IsNullOrWhiteSpace(maskedPurpose) ? ExpenseStatus.NeedsDetails : ExpenseStatus.ReadyToPost,
            CreatedUtc = nowUtc
        };
    }

    public void SetCategory(Guid accountId) => CategoryAccountId = accountId;

    public void SetPurpose(string maskedPurpose)
    {
        Purpose = Clip(maskedPurpose);
        if (Status == ExpenseStatus.NeedsDetails && !string.IsNullOrWhiteSpace(Purpose))
            Status = ExpenseStatus.ReadyToPost;
    }

    public void SetPersonalCardChoice(PersonalCardChoice choice) => PersonalCardChoice = choice;

    /// <summary>A card-paid expense that matches a line already in the books attaches to it instead of posting again.</summary>
    public void AttachToStagedRow(Guid stagedRowId)
    {
        MatchedStagedRowId = stagedRowId;
        Status = ExpenseStatus.Matched;
    }

    public void AttachToEntry(Guid entryId)
    {
        MatchedEntryId = entryId;
        Status = ExpenseStatus.Matched;
    }

    public void AttachReceipt(Guid paperId) => ReceiptPaperId = paperId;

    public void MarkPosted(Guid entryId) => (Status, PostedEntryId) = (ExpenseStatus.Posted, entryId);
}
