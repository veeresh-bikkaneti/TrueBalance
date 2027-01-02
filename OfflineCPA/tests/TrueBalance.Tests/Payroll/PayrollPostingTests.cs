using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace TrueBalance.Tests.Payroll;

/// <summary>
/// Domain rules for one payroll run and one tax payment: employee lines must add up to gross minus net, an employer line
/// needs its expense account, every line needs a tax type and side, and a run needs a named person. Ids here are fake.
/// </summary>
public sealed class PayrollPostingTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateOnly End = new(2026, 1, 31);
    private static readonly Guid Wages = Guid.NewGuid();
    private static readonly Guid Bank = Guid.NewGuid();
    private static readonly Guid Federal = Guid.NewGuid();
    private static readonly Guid Medicare = Guid.NewGuid();
    private static readonly Guid Expense = Guid.NewGuid();

    [Fact]
    public void Employee_lines_plus_net_equal_gross_and_the_pay_date_and_boxes_default()
    {
        var record = Run(1000m, 700m, Employee(Federal, 200m, PayrollTaxType.FederalIncome),
            Employee(Medicare, 100m, PayrollTaxType.Medicare));

        Assert.Equal(record.Gross, record.Net + record.Withheld);
        Assert.Equal(End, record.EffectivePayDate);
        Assert.Equal(1000m, record.Box1Wages);
        Assert.Equal(1000m, record.Box3Wages);
        Assert.Equal(1000m, record.Box5Wages);
        Assert.Equal(0m, record.EmployerTax);
        Assert.False(record.NeedsDetails);
    }

    [Fact]
    public void Employer_lines_sit_outside_the_gross_minus_net_rule()
    {
        var record = Run(1000m, 700m, Employee(Federal, 200m, PayrollTaxType.FederalIncome),
            Employee(Medicare, 100m, PayrollTaxType.Medicare),
            PayrollWithholdingLine.Create(Medicare, "Medicare employer share", 100m, PayrollTaxType.Medicare, PayrollSide.Employer, Expense));

        Assert.Equal(300m, record.Withheld);
        Assert.Equal(100m, record.EmployerTax);
    }

    [Fact]
    public void Employee_lines_that_do_not_add_up_to_gross_minus_net_are_refused()
    {
        var refused = Assert.Throws<LedgerRuleException>(() => Run(1000m, 700m, Employee(Federal, 200m, PayrollTaxType.FederalIncome)));

        Assert.Contains("add up", refused.Message);
    }

    [Fact]
    public void A_run_with_no_person_is_refused()
    {
        var refused = Assert.Throws<LedgerRuleException>(() => Run(1000m, 700m, person: "  ",
            Employee(Federal, 200m, PayrollTaxType.FederalIncome), Employee(Medicare, 100m, PayrollTaxType.Medicare)));

        Assert.Contains("Say who", refused.Message);
    }

    [Fact]
    public void A_line_with_no_tax_type_or_side_is_refused()
    {
        var refused = Assert.Throws<LedgerRuleException>(() => Run(1000m, 700m,
            PayrollWithholdingLine.Create(Federal, "Federal", 200m, null, PayrollSide.Employee, null),
            Employee(Medicare, 100m, PayrollTaxType.Medicare)));

        Assert.Contains("tax type", refused.Message);
    }

    [Fact]
    public void An_employer_line_without_its_expense_account_is_refused()
    {
        Assert.Throws<LedgerRuleException>(() =>
            PayrollWithholdingLine.Create(Medicare, "Medicare", 100m, PayrollTaxType.Medicare, PayrollSide.Employer, null));
    }

    [Fact]
    public void W2_boxes_can_be_entered_for_a_run_and_a_negative_box_is_refused()
    {
        var record = PayrollRecord.Create(Start, End, null, "Person A", 1000m, 700m, Wages, Bank,
            new[] { Employee(Federal, 200m, PayrollTaxType.FederalIncome), Employee(Medicare, 100m, PayrollTaxType.Medicare) },
            Now, box1Wages: 900m);
        Assert.Equal(900m, record.Box1Wages);

        Assert.Throws<LedgerRuleException>(() => PayrollRecord.Create(Start, End, null, "Person A", 1000m, 700m, Wages, Bank,
            new[] { Employee(Federal, 200m, PayrollTaxType.FederalIncome), Employee(Medicare, 100m, PayrollTaxType.Medicare) },
            Now, box3Wages: -1m));
    }

    [Fact]
    public void A_payment_for_form_941_needs_a_quarter_and_form_940_must_not_have_one()
    {
        var line = PayrollTaxPaymentLine.Create(Federal, 100m);

        Assert.Throws<LedgerRuleException>(() => PayrollTaxPayment.Create(Guid.NewGuid(), End, PayrollForm.Form941, 2026, null,
            Bank, new[] { line }, Now));
        Assert.Throws<LedgerRuleException>(() => PayrollTaxPayment.Create(Guid.NewGuid(), End, PayrollForm.Form941, 2026, 5,
            Bank, new[] { line }, Now));
        Assert.Throws<LedgerRuleException>(() => PayrollTaxPayment.Create(Guid.NewGuid(), End, PayrollForm.Form940, 2026, 4,
            Bank, new[] { line }, Now));

        var year = PayrollTaxPayment.Create(Guid.NewGuid(), End, PayrollForm.Form940, 2026, null, Bank, new[] { line }, Now);
        Assert.Null(year.Quarter);
    }

    [Fact]
    public void A_payment_cannot_name_the_same_account_twice()
    {
        var twice = new[] { PayrollTaxPaymentLine.Create(Federal, 100m), PayrollTaxPaymentLine.Create(Federal, 50m) };

        Assert.Throws<LedgerRuleException>(() => PayrollTaxPayment.Create(Guid.NewGuid(), End, PayrollForm.Form941, 2026, 1,
            Bank, twice, Now));
    }

    private static PayrollRecord Run(decimal gross, decimal net, params PayrollWithholdingLine[] lines)
        => Run(gross, net, "Person A", lines);

    private static PayrollRecord Run(decimal gross, decimal net, string? person, params PayrollWithholdingLine[] lines)
        => PayrollRecord.Create(Start, End, null, person, gross, net, Wages, Bank, lines, Now);

    private static PayrollWithholdingLine Employee(Guid account, decimal amount, PayrollTaxType type)
        => PayrollWithholdingLine.Create(account, type.ToString(), amount, type, PayrollSide.Employee, null);
}
