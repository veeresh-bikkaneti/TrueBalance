using Domain.Enums;
using Domain.Ledger;

namespace Domain.Entities;

/// <summary>
/// One person's payroll run: gross pay, the net they take home, and the tax lines. Employee lines come out of gross pay and
/// must add up to gross minus net. Employer lines are the business's own share: each one debits the employer tax expense
/// account the person picked and credits the payable. Posting writes one balanced journal entry.
/// </summary>
public sealed class PayrollRecord
{
    public const int MaxPersonLabel = 100;

    public Guid Id { get; private set; } = Guid.NewGuid();
    /// <summary>First day of the pay period.</summary>
    public DateOnly PeriodStart { get; private set; }
    /// <summary>Last day of the pay period.</summary>
    public DateOnly PeriodEnd { get; private set; }
    /// <summary>The date of the journal entry. Backfilled from PeriodEnd for runs saved before this field existed.</summary>
    public DateOnly? PayDate { get; private set; }
    /// <summary>Who the run is for, masked. Null on runs saved before this field existed.</summary>
    public string? PersonLabel { get; private set; }
    public decimal Gross { get; private set; }
    public decimal Net { get; private set; }
    /// <summary>W-2 box 1 wages. Defaults to gross. Null on runs saved before this field existed.</summary>
    public decimal? Box1Wages { get; private set; }
    /// <summary>W-2 box 3 (Social Security) wages. Defaults to gross.</summary>
    public decimal? Box3Wages { get; private set; }
    /// <summary>W-2 box 5 (Medicare) wages. Defaults to gross.</summary>
    public decimal? Box5Wages { get; private set; }
    /// <summary>The expense account the gross pay is debited to, picked by the person. Never guessed.</summary>
    public Guid WageAccountId { get; private set; }
    /// <summary>The account the net pay comes out of, picked by the person. Never guessed.</summary>
    public Guid NetAccountId { get; private set; }
    public Guid? PostedEntryId { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public DateTime? PostedUtc { get; private set; }

    private readonly List<PayrollWithholdingLine> _withholdings = new();

    public IReadOnlyList<PayrollWithholdingLine> Withholdings => _withholdings;

    /// <summary>What came out of gross pay: every line that is not an employer share.</summary>
    public decimal Withheld => _withholdings.Where(l => l.Side != PayrollSide.Employer).Sum(l => l.Amount);

    /// <summary>The business's own share: the employer lines.</summary>
    public decimal EmployerTax => _withholdings.Where(l => l.Side == PayrollSide.Employer).Sum(l => l.Amount);

    public DateOnly EffectivePayDate => PayDate ?? PeriodEnd;

    /// <summary>True for runs saved before the person, tax type, side or W-2 boxes were recorded. Nothing is guessed for them.</summary>
    public bool NeedsDetails => string.IsNullOrWhiteSpace(PersonLabel) || Box1Wages is null || Box3Wages is null
        || Box5Wages is null || _withholdings.Any(l => l.TaxType is null || l.Side is null);

    private PayrollRecord()
    {
    }

    /// <summary>
    /// Creates an unposted payroll run. Invariants: the period ends on or after it starts, gross and net pay are more than
    /// zero, a person is named, every line has a tax type, a side and an amount above zero, and the employee lines add up to
    /// gross minus net. Nothing is guessed: the accounts, person and tax types come from the caller.
    /// </summary>
    /// <exception cref="LedgerRuleException">Invariant violated.</exception>
    public static PayrollRecord Create(DateOnly periodStart, DateOnly periodEnd, DateOnly? payDate, string? personLabel,
        decimal gross, decimal net, Guid wageAccountId, Guid netAccountId, IEnumerable<PayrollWithholdingLine> withholdings,
        DateTime nowUtc, decimal? box1Wages = null, decimal? box3Wages = null, decimal? box5Wages = null)
    {
        ArgumentNullException.ThrowIfNull(withholdings);
        if (periodEnd < periodStart)
            throw new LedgerRuleException("A pay period cannot end before it starts.");
        Money.Validated(gross);
        Money.Validated(net);
        if (gross <= 0m)
            throw new LedgerRuleException("Gross pay must be more than zero.");
        if (net <= 0m)
            throw new LedgerRuleException("Net pay must be more than zero.");
        if (wageAccountId == Guid.Empty)
            throw new LedgerRuleException("Pick the wage expense account first.");
        if (netAccountId == Guid.Empty)
            throw new LedgerRuleException("Pick the account the net pay comes out of first.");

        var label = (personLabel ?? string.Empty).Trim();
        if (label.Length == 0)
            throw new LedgerRuleException("Say who this pay is for.");
        if (box1Wages is < 0m || box3Wages is < 0m || box5Wages is < 0m)
            throw new LedgerRuleException("W-2 wages can't be negative.");

        var lines = withholdings.ToList();
        if (lines.Any(l => l.Amount <= 0m))
            throw new LedgerRuleException("A withholding line must be more than zero.");
        if (lines.Any(l => l.TaxType is null || l.Side is null))
            throw new LedgerRuleException("Pick the tax type and the employee or employer side for every line.");

        var record = new PayrollRecord
        {
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            PayDate = payDate ?? periodEnd,
            PersonLabel = label.Length > MaxPersonLabel ? label[..MaxPersonLabel] : label,
            Gross = gross,
            Net = net,
            Box1Wages = box1Wages ?? gross,
            Box3Wages = box3Wages ?? gross,
            Box5Wages = box5Wages ?? gross,
            WageAccountId = wageAccountId,
            NetAccountId = netAccountId,
            CreatedUtc = nowUtc
        };
        record._withholdings.AddRange(lines);

        // The one rule that keeps the entry balanced: gross paid out equals net plus everything withheld from the person.
        if (record.Withheld != gross - net)
            throw new LedgerRuleException(
                $"The employee withholding lines add up to {record.Withheld:0.00}, but gross pay of {gross:0.00} minus net pay of {net:0.00} is {gross - net:0.00}. They must match.");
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

/// <summary>
/// One line of a payroll run: the liability account it is credited to, what it is for, and whether it came out of the
/// person's pay or is the business's share. An employer line also names the expense account it debits.
/// </summary>
public sealed class PayrollWithholdingLine
{
    public const int MaxLabel = 100;

    public Guid Id { get; private set; } = Guid.NewGuid();
    /// <summary>The liability account this line is credited to.</summary>
    public Guid AccountId { get; private set; }
    /// <summary>What was withheld, in the person's words. Masked.</summary>
    public string Label { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    /// <summary>The tax this line is for. Null on lines saved before this field existed.</summary>
    public PayrollTaxType? TaxType { get; private set; }
    /// <summary>Employee or employer share. Null on lines saved before this field existed.</summary>
    public PayrollSide? Side { get; private set; }
    /// <summary>The employer tax expense account an employer line debits. Null on employee lines.</summary>
    public Guid? ExpenseAccountId { get; private set; }

    private PayrollWithholdingLine()
    {
    }

    /// <param name="maskedLabel">Text that has already passed the PII masker.</param>
    /// <exception cref="LedgerRuleException">An employer line has no expense account, or the amount is not valid money.</exception>
    public static PayrollWithholdingLine Create(Guid accountId, string? maskedLabel, decimal amount, PayrollTaxType? taxType,
        PayrollSide? side, Guid? expenseAccountId)
    {
        if (accountId == Guid.Empty)
            throw new LedgerRuleException("A withholding line needs an account.");
        Money.Validated(amount);
        var isEmployer = side == PayrollSide.Employer;
        if (isEmployer && (expenseAccountId is null || expenseAccountId == Guid.Empty))
            throw new LedgerRuleException("Pick the employer tax expense account for each employer line.");
        var label = (maskedLabel ?? string.Empty).Trim();
        return new PayrollWithholdingLine
        {
            AccountId = accountId,
            Label = label.Length > MaxLabel ? label[..MaxLabel] : label,
            Amount = amount,
            TaxType = taxType,
            Side = side,
            ExpenseAccountId = isEmployer ? expenseAccountId : null
        };
    }
}
