using Domain.Ledger;

namespace Domain.Entities;

/// <summary>
/// One payroll period: the gross pay for the period, the net the person takes home, and the
/// withholding lines that make up the difference. Posting it writes one balanced journal entry,
/// so pay is booked gross to net instead of as a single net figure.
/// </summary>
public sealed class PayrollRecord
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    /// <summary>First day of the pay period.</summary>
    public DateOnly PeriodStart { get; private set; }
    /// <summary>Last day of the pay period. Also the date of the journal entry, because that is the pay date.</summary>
    public DateOnly PeriodEnd { get; private set; }
    /// <summary>Gross pay. Debited to the wage expense account when posted.</summary>
    public decimal Gross { get; private set; }
    /// <summary>Net pay. Credited to the account the money comes out of when posted.</summary>
    public decimal Net { get; private set; }
    /// <summary>The expense account the gross pay is debited to, picked by the person. Never guessed.</summary>
    public Guid WageAccountId { get; private set; }
    /// <summary>The account the net pay comes out of, picked by the person. Never guessed.</summary>
    public Guid NetAccountId { get; private set; }
    public Guid? PostedEntryId { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public DateTime? PostedUtc { get; private set; }

    private readonly List<PayrollWithholdingLine> _withholdings = new();

    public IReadOnlyList<PayrollWithholdingLine> Withholdings => _withholdings;

    /// <summary>Everything withheld from this period's gross pay.</summary>
    public decimal Withheld => _withholdings.Sum(l => l.Amount);

    private PayrollRecord()
    {
    }

    /// <summary>
    /// Creates an unposted payroll record. Invariants: the period ends on or after it starts, gross and
    /// net pay are more than zero, every withholding line is more than zero, and the withholding lines
    /// add up to gross minus net. Nothing is guessed: the accounts come from the caller.
    /// </summary>
    /// <exception cref="LedgerRuleException">Invariant violated.</exception>
    public static PayrollRecord Create(DateOnly periodStart, DateOnly periodEnd, decimal gross, decimal net,
        Guid wageAccountId, Guid netAccountId, IEnumerable<PayrollWithholdingLine> withholdings, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(withholdings);
        if (periodEnd < periodStart)
            throw new LedgerRuleException("A pay period cannot end before it starts.");
        Money.Validated(gross, nameof(gross));
        Money.Validated(net, nameof(net));
        if (gross <= 0m)
            throw new LedgerRuleException("Gross pay must be more than zero.");
        if (net <= 0m)
            throw new LedgerRuleException("Net pay must be more than zero.");
        if (wageAccountId == Guid.Empty)
            throw new LedgerRuleException("Pick the wage expense account first.");
        if (netAccountId == Guid.Empty)
            throw new LedgerRuleException("Pick the account the net pay comes out of first.");

        var lines = withholdings.ToList();
        if (lines.Any(l => l.Amount <= 0m))
            throw new LedgerRuleException("A withholding line must be more than zero.");

        var record = new PayrollRecord
        {
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Gross = gross,
            Net = net,
            WageAccountId = wageAccountId,
            NetAccountId = netAccountId,
            CreatedUtc = nowUtc
        };
        record._withholdings.AddRange(lines);

        // The one rule that keeps the entry balanced: gross paid out equals net plus everything withheld.
        if (record.Withheld != gross - net)
            throw new LedgerRuleException(
                $"The withholding lines add up to {record.Withheld:0.00}, but gross pay of {gross:0.00} minus net pay of {net:0.00} is {gross - net:0.00}. They must match.");
        return record;
    }

    /// <summary>Records the journal entry that posted this payroll. A record posts once.</summary>
    public void MarkPosted(Guid entryId, DateTime nowUtc)
    {
        if (PostedEntryId is not null)
            throw new LedgerRuleException("This payroll period is already posted.");
        PostedEntryId = entryId;
        PostedUtc = nowUtc;
    }
}

/// <summary>One line withheld from a payroll period, for example the tax the entry credits to a payable account.</summary>
public sealed class PayrollWithholdingLine
{
    public const int MaxLabel = 100;

    public Guid Id { get; private set; } = Guid.NewGuid();
    /// <summary>The liability account this withholding is credited to.</summary>
    public Guid AccountId { get; private set; }
    /// <summary>What was withheld, in the person's words. Masked.</summary>
    public string Label { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }

    private PayrollWithholdingLine()
    {
    }

    /// <param name="maskedLabel">Text that has already passed the PII masker.</param>
    public static PayrollWithholdingLine Create(Guid accountId, string? maskedLabel, decimal amount)
    {
        if (accountId == Guid.Empty)
            throw new LedgerRuleException("A withholding line needs an account.");
        Money.Validated(amount, nameof(amount));
        var label = (maskedLabel ?? string.Empty).Trim();
        return new PayrollWithholdingLine
        {
            AccountId = accountId,
            Label = label.Length > MaxLabel ? label[..MaxLabel] : label,
            Amount = amount
        };
    }
}
