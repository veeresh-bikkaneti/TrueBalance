using Application.GuidedMoney;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Payroll;

/// <summary>W-2 boxes for one person, added up from the live runs of the year. Boxes 2, 4 and 6 are the employee withholding.</summary>
public sealed record PayrollYearPerson(string? PersonLabel, decimal Box1Wages, decimal Box2FederalWithheld,
    decimal Box3SocialSecurityWages, decimal Box4SocialSecurityWithheld, decimal Box5MedicareWages,
    decimal Box6MedicareWithheld, bool NeedsDetails);

/// <summary>
/// One quarter. <c>Matches</c> compares every recorded tax line in the quarter with the live credits the ledger holds on
/// payroll liability accounts. A payroll entry posted outside the run screen makes it false.
/// </summary>
public sealed record PayrollQuarterTotals(int Quarter, int Runs, decimal Wages, decimal FederalWithheld,
    decimal SocialSecurityAndMedicare, decimal Form941Deposit, decimal StateIncomeWithheld, decimal RecordedLines,
    decimal LedgerCredits, bool Matches, decimal Owed941, decimal OwedStateIncome);

/// <summary>A payroll liability account and what is owed on it now: its credit balance, never below zero.</summary>
public sealed record PayrollLiabilityAccount(Guid AccountId, string Code, string Name, decimal Balance);

public sealed record PayrollYearSummary(int Year, decimal WagesPaid, int RunCount, IReadOnlyList<PayrollYearPerson> People,
    IReadOnlyList<PayrollQuarterTotals> Quarters, decimal Form940Total, decimal Owed940, decimal TotalOwed,
    IReadOnlyList<PayrollLiabilityAccount> PayrollAccounts, IReadOnlyList<FlowAccount> BankAccounts, IReadOnlyList<FlowAccount> ExpenseAccounts)
{
    /// <summary>What is still owed for one payment choice: a quarter of Form 941 or state income tax, or the Form 940 year.</summary>
    public decimal OwedFor(PayrollForm form, int? quarter) => form switch
    {
        PayrollForm.Form941 => Quarters.FirstOrDefault(q => q.Quarter == quarter)?.Owed941 ?? 0m,
        PayrollForm.StateIncome => Quarters.FirstOrDefault(q => q.Quarter == quarter)?.OwedStateIncome ?? 0m,
        _ => Owed940
    };
}

/// <summary>The runs whose journal entry is still posted. A reversed run drops out of every total.</summary>
internal static class PayrollRuns
{
    public static async Task<IReadOnlyList<PayrollRecord>> LiveAsync(IPayrollStore payroll, FlowEntryReads entries, CancellationToken ct)
    {
        var live = new List<PayrollRecord>();
        foreach (var run in await payroll.ListAsync(ct))
        {
            if (run.PostedEntryId is { } entryId && await entries.IsPostedAsync(entryId, ct))
                live.Add(run);
        }
        return live;
    }
}

/// <summary>
/// The Year screen's numbers: W-2 boxes per person, Form 941 and state income tax by quarter, Form 940 for the year, and what
/// is still owed. Reversed runs and reversed payments are left out. Nothing is written here.
/// </summary>
public sealed class GetPayrollYear(IPayrollStore payroll, IPayrollTaxPaymentStore payments, ILedgerStore ledger, FlowEntryReads entries)
{
    public async Task<PayrollYearSummary> GetAsync(int year, CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var payrollIds = accounts
            .Where(a => a.Type == AccountType.Liability && a.Kind == AccountKind.PayrollLiability)
            .Select(a => a.Id).ToHashSet();
        var runs = (await PayrollRuns.LiveAsync(payroll, entries, ct)).Where(r => r.EffectivePayDate.Year == year).ToList();
        var livePayments = await LivePaymentsAsync(year, ct);
        var credits = (await entries.LiveLinesAsync(ct))
            .Where(l => payrollIds.Contains(l.AccountId) && l.Amount < 0m && l.Date.Year == year).ToList();

        var people = runs.GroupBy(r => r.PersonLabel)
            .Select(g => Person(g.Key, g.ToList()))
            .OrderBy(p => p.PersonLabel is null ? 1 : 0).ThenBy(p => p.PersonLabel, StringComparer.Ordinal)
            .ToList();
        var quarters = Enumerable.Range(1, 4).Select(q => Quarter(q, runs, credits, livePayments)).ToList();

        var allLines = runs.SelectMany(r => r.Withholdings).ToList();
        var form940 = Both(allLines, PayrollTaxType.FederalUnemployment);
        var owed940 = Math.Max(0m, form940 - Paid(livePayments, PayrollForm.Form940, null));

        var balances = await ledger.GetAccountBalancesAsync(ct);
        var creditOwed = balances.Where(b => payrollIds.Contains(b.AccountId)).Sum(b => Math.Max(0m, -b.Balance));
        var owedSum = quarters.Sum(q => q.Owed941 + q.OwedStateIncome) + owed940;

        return new PayrollYearSummary(year, runs.Sum(r => r.Gross), runs.Count, people, quarters, form940, owed940,
            Math.Min(owedSum, creditOwed),
            accounts.Where(a => a.IsActive && payrollIds.Contains(a.Id))
                .Select(a => new PayrollLiabilityAccount(a.Id, a.Code, a.Name,
                    Math.Max(0m, -(balances.FirstOrDefault(b => b.AccountId == a.Id)?.Balance ?? 0m)))).ToList(),
            accounts.Where(a => a.IsActive && a.Kind is (AccountKind.Bank or AccountKind.CreditCard)).Select(ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Expense).Select(ToFlow).ToList());
    }

    private async Task<IReadOnlyList<PayrollTaxPayment>> LivePaymentsAsync(int year, CancellationToken ct)
    {
        var live = await entries.LivePostedEntryIdsAsync(PayrollTaxPayment.LinkSource, ct);
        return (await payments.ListPaymentsAsync(ct))
            .Where(p => p.Year == year && p.PostedEntryId is { } id && live.Contains(id))
            .ToList();
    }

    private static PayrollYearPerson Person(string? label, IReadOnlyList<PayrollRecord> rows)
    {
        var lines = rows.SelectMany(r => r.Withholdings).ToList();
        return new PayrollYearPerson(label, rows.Sum(r => r.Box1Wages ?? 0m), Employee(lines, PayrollTaxType.FederalIncome),
            rows.Sum(r => r.Box3Wages ?? 0m), Employee(lines, PayrollTaxType.SocialSecurity),
            rows.Sum(r => r.Box5Wages ?? 0m), Employee(lines, PayrollTaxType.Medicare),
            rows.Any(r => r.NeedsDetails));
    }

    private static PayrollQuarterTotals Quarter(int q, IReadOnlyList<PayrollRecord> runs, IReadOnlyList<LiveMoneyLine> credits,
        IReadOnlyList<PayrollTaxPayment> payments)
    {
        var inQuarter = runs.Where(r => QuarterOf(r.EffectivePayDate) == q).ToList();
        var lines = inQuarter.SelectMany(r => r.Withholdings).ToList();
        var federal = Employee(lines, PayrollTaxType.FederalIncome);
        var socialSecurityAndMedicare = Both(lines, PayrollTaxType.SocialSecurity) + Both(lines, PayrollTaxType.Medicare);
        var deposit = federal + socialSecurityAndMedicare;
        var state = Employee(lines, PayrollTaxType.StateIncome);
        var recorded = lines.Sum(l => l.Amount);
        var ledgerCredits = credits.Where(c => QuarterOf(c.Date) == q).Sum(c => -c.Amount);
        return new PayrollQuarterTotals(q, inQuarter.Count, inQuarter.Sum(r => r.Gross), federal, socialSecurityAndMedicare,
            deposit, state, recorded, ledgerCredits, Math.Abs(recorded - ledgerCredits) < 0.005m,
            Math.Max(0m, deposit - Paid(payments, PayrollForm.Form941, q)),
            Math.Max(0m, state - Paid(payments, PayrollForm.StateIncome, q)));
    }

    /// <summary>The employee share of one tax. Legacy lines with no side count as withheld from pay.</summary>
    private static decimal Employee(IEnumerable<PayrollWithholdingLine> lines, PayrollTaxType type)
        => lines.Where(l => l.TaxType == type && l.Side != PayrollSide.Employer).Sum(l => l.Amount);

    /// <summary>Both halves of one tax: the employee share and the employer share.</summary>
    private static decimal Both(IEnumerable<PayrollWithholdingLine> lines, PayrollTaxType type)
        => lines.Where(l => l.TaxType == type).Sum(l => l.Amount);

    private static decimal Paid(IEnumerable<PayrollTaxPayment> payments, PayrollForm form, int? quarter)
        => payments.Where(p => p.Form == form && p.Quarter == quarter).Sum(p => p.Total);

    private static int QuarterOf(DateOnly date) => (date.Month - 1) / 3 + 1;

    private static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);
}
