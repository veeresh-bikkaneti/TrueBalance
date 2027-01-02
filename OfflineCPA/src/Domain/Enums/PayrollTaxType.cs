namespace Domain.Enums;

/// <summary>The tax a payroll line is for. The person picks it; it is never guessed from an account name.</summary>
public enum PayrollTaxType
{
    FederalIncome,
    SocialSecurity,
    Medicare,
    StateIncome,
    FederalUnemployment,
    StateUnemployment,
    Other
}

/// <summary>Whether a payroll line came out of the person's pay (Employee) or is the business's own share (Employer).</summary>
public enum PayrollSide
{
    Employee,
    Employer
}

/// <summary>The payroll payment a tax payment settles: Form 941 by quarter, Form 940 by year, or state income tax withheld by quarter.</summary>
public enum PayrollForm
{
    Form941,
    Form940,
    StateIncome
}
