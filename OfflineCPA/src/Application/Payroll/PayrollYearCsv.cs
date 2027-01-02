using System.Globalization;
using Application.Csv;

namespace Application.Payroll;

/// <summary>The Year screen's totals as a CSV. Every amount comes from posted runs and payments; nothing is calculated here.</summary>
public static class PayrollYearCsv
{
    public static string Build(PayrollYearSummary summary)
    {
        var lines = new List<string>
        {
            Line("Year", summary.Year.ToString(CultureInfo.InvariantCulture)),
            Line("Note", "Totals from posted runs and payments, not calculated for you"),
            string.Empty,
            Line("Section", "Item", "Amount", "Owed now"),
            Line("Wages", "Gross wages paid", Money(summary.WagesPaid), string.Empty),
        };
        foreach (var person in summary.People)
        {
            var name = person.PersonLabel ?? "No name given";
            lines.Add(Line("W-2", $"{name}: box 1 wages", Money(person.Box1Wages), string.Empty));
            lines.Add(Line("W-2", $"{name}: box 2 federal withheld", Money(person.Box2FederalWithheld), string.Empty));
            lines.Add(Line("W-2", $"{name}: box 3 social security wages", Money(person.Box3SocialSecurityWages), string.Empty));
            lines.Add(Line("W-2", $"{name}: box 4 social security withheld", Money(person.Box4SocialSecurityWithheld), string.Empty));
            lines.Add(Line("W-2", $"{name}: box 5 medicare wages", Money(person.Box5MedicareWages), string.Empty));
            lines.Add(Line("W-2", $"{name}: box 6 medicare withheld", Money(person.Box6MedicareWithheld), string.Empty));
        }
        foreach (var quarter in summary.Quarters)
        {
            lines.Add(Line("Form 941", $"Q{quarter.Quarter} deposit", Money(quarter.Form941Deposit), Money(quarter.Owed941)));
            lines.Add(Line("State income tax", $"Q{quarter.Quarter} withheld", Money(quarter.StateIncomeWithheld), Money(quarter.OwedStateIncome)));
        }
        lines.Add(Line("Form 940", "Year total", Money(summary.Form940Total), Money(summary.Owed940)));
        foreach (var account in summary.PayrollAccounts)
            lines.Add(Line("Payroll liability", $"{account.Code} {account.Name}", string.Empty, Money(account.Balance)));
        return string.Join("\r\n", lines) + "\r\n";
    }

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Line(params string[] cells) => string.Join(",", cells.Select(CsvCell.Escape));
}
