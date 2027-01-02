using Domain.Enums;
using Domain.Ledger;

namespace Domain.Entities;

/// <summary>
/// One payment of payroll taxes: the amounts paid off each payroll liability account, for one form and one period. It is
/// posted as a journal entry through the guided money poster, so reversing that entry reverses the payment.
/// </summary>
public sealed class PayrollTaxPayment
{
    /// <summary>The link source the poster files this payment under.</summary>
    public const string LinkSource = "payroll-tax-payment";

    public Guid Id { get; private set; }
    public DateOnly PayDate { get; private set; }
    public PayrollForm Form { get; private set; }
    public int Year { get; private set; }

    /// <summary>1 to 4 for Form 941 and state income tax. Null for Form 940, which is a year total.</summary>
    public int? Quarter { get; private set; }

    public Guid PaidFromAccountId { get; private set; }
    public Guid? PostedEntryId { get; private set; }
    public DateTime CreatedUtc { get; private set; }

    private readonly List<PayrollTaxPaymentLine> _lines = new();

    public IReadOnlyList<PayrollTaxPaymentLine> Lines => _lines;

    public decimal Total => _lines.Sum(l => l.Amount);

    private PayrollTaxPayment()
    {
    }

    /// <exception cref="LedgerRuleException">The form and quarter do not agree, or a line is missing or repeated.</exception>
    public static PayrollTaxPayment Create(Guid id, DateOnly payDate, PayrollForm form, int year, int? quarter,
        Guid paidFromAccountId, IEnumerable<PayrollTaxPaymentLine> lines, DateTime nowUtc)
    {
        if (form == PayrollForm.Form940)
        {
            if (quarter is not null)
                throw new LedgerRuleException("Form 940 is a year total, so it has no quarter.");
        }
        else if (quarter is null or < 1 or > 4)
        {
            throw new LedgerRuleException("Pick the quarter this payment covers.");
        }
        if (year < 2000 || year > 2999)
            throw new LedgerRuleException("Pick the tax year.");
        if (paidFromAccountId == Guid.Empty)
            throw new LedgerRuleException("Pick the bank or card account it was paid from.");

        var list = lines.ToList();
        if (list.Count == 0)
            throw new LedgerRuleException("Enter the amount paid on each payroll liability account.");
        if (list.Select(l => l.AccountId).Distinct().Count() != list.Count)
            throw new LedgerRuleException("Each payroll account can appear once in a payment.");

        var payment = new PayrollTaxPayment
        {
            Id = id,
            PayDate = payDate,
            Form = form,
            Year = year,
            Quarter = form == PayrollForm.Form940 ? null : quarter,
            PaidFromAccountId = paidFromAccountId,
            CreatedUtc = nowUtc
        };
        payment._lines.AddRange(list);
        return payment;
    }

    /// <summary>Records the entry that posted this payment. A payment posts once.</summary>
    public void MarkPosted(Guid entryId)
    {
        if (PostedEntryId is not null)
            throw new LedgerRuleException("This payroll payment is already posted.");
        PostedEntryId = entryId;
    }
}

/// <summary>One payroll liability account and the amount paid off it. Positive amounts debit the liability.</summary>
public sealed class PayrollTaxPaymentLine
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid AccountId { get; private set; }
    public decimal Amount { get; private set; }

    private PayrollTaxPaymentLine()
    {
    }

    public static PayrollTaxPaymentLine Create(Guid accountId, decimal amount)
    {
        if (accountId == Guid.Empty)
            throw new LedgerRuleException("Pick a payroll liability account for each line.");
        Money.Validated(amount);
        if (amount <= 0m)
            throw new LedgerRuleException("Enter the amount, like 1236.40.");
        return new PayrollTaxPaymentLine { AccountId = accountId, Amount = amount };
    }
}
