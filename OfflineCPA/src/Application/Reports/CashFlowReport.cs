using System.Globalization;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;

namespace Application.Reports;

/// <summary>
/// One account's movement in the period, expressed as its effect on cash.
/// Section is one of the <see cref="CashFlowReport"/> section names: Operating,
/// Working capital, Investing, Financing or Cash.
/// </summary>
public sealed record CashFlowLine(string Code, string Name, string Section, decimal Amount);

/// <summary>
/// The indirect-method cash-flow report for an inclusive date range. Every figure is a
/// decimal; positive always means money came in. NetChangeInCash is what the sections
/// add up to; ActualCashChange is what the cash accounts themselves moved; the two must
/// be equal, and when they are not the difference and a visible error are returned —
/// a mismatch is never hidden.
/// </summary>
public sealed record CashFlowResult(
    DateOnly From,
    DateOnly To,
    decimal NetIncome,
    decimal WorkingCapitalChange,
    decimal InvestingChange,
    decimal FinancingChange,
    decimal NetChangeInCash,
    decimal ActualCashChange,
    decimal TieOutDifference,
    bool TiesOut,
    string? TieOutError,
    IReadOnlyList<CashFlowLine> Lines);

/// <summary>
/// Builds a cash-flow report (indirect method) from the posted ledger lines in an
/// inclusive date range. Read-only: it never posts. Free text (account names) is masked.
///
/// Method. Every ledger line is a signed amount, positive for a debit. Each account's
/// movement in the range is the sum of its lines. The report expresses every movement as
/// its effect on cash, positive meaning money came in:
/// - Revenue and expense accounts feed net income: effect = -movement (a revenue credit
///   is income, an expense debit is a cost).
/// - Every other non-cash account feeds its section with effect = -movement (an asset
///   purchase is money out; a loan received or an owner contribution is money in).
/// - Cash accounts show their own movement (a debit to checking is money in).
/// Because a balanced range sums to zero across all accounts, the sections always add up
/// to the actual cash movement; the tie-out below proves it on every run and surfaces a
/// visible error when the books do not balance.
///
/// Section rule (first match wins; the seeded kind is the chart's own label and wins over
/// every heuristic):
/// 1. Cash — kind is Bank. When the kind is unset (null or NotSure), an account is also
///    cash when its code starts with "10" or its name contains "cash", "bank",
///    "checking" or "savings" (case-insensitive). This is the documented cash rule.
/// 2. Investing — kind is FixedAsset or AccumulatedDepreciation (fixed asset accounts).
/// 3. Financing — kind is Loan, OwnerDraws, OwnerContributions or StartingBalances
///    (loan and equity accounts), and any remaining Equity-type account.
/// 4. Working capital — every remaining Asset or Liability account (receivables,
///    inventory, payables, payroll liabilities, credit cards).
/// 5. Operating — Revenue and Expense accounts (they feed net income, not a section).
/// A ledger line whose account is not on the chart is treated the way the other reports
/// treat it: a credit is uncategorized income (Operating), a debit is an uncategorized
/// asset (Working capital). It is never treated as cash, so it can never inflate the
/// actual cash movement; when the books balance the tie-out still holds, and when they
/// do not the visible error names the difference.
/// </summary>
public sealed class CashFlowReport(ILedgerStore ledger, IPiiMasker masker)
{
    public const string SectionOperating = "Operating";
    public const string SectionWorkingCapital = "Working capital";
    public const string SectionInvesting = "Investing";
    public const string SectionFinancing = "Financing";
    public const string SectionCash = "Cash";

    /// <summary>Section display order, operating first and the cash accounts last.</summary>
    private static readonly string[] SectionOrder =
        { SectionOperating, SectionWorkingCapital, SectionInvesting, SectionFinancing, SectionCash };

    public async Task<CashFlowResult> HandleAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from)
            throw new ArgumentOutOfRangeException(nameof(to), "The end date is before the start date.");

        var accounts = await ledger.GetAccountsAsync(ct);
        var lines = await ledger.GetLedgerLinesAsync(from, to, ct);

        var sectionById = accounts.ToDictionary(a => a.Id, SectionOf);
        var accountById = accounts.ToDictionary(a => a.Id);
        // Signed movement per account over the range, debit positive.
        var movement = lines.GroupBy(l => l.AccountId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));

        var detail = new List<CashFlowLine>();
        var sectionTotals = SectionOrder.ToDictionary(s => s, _ => 0m);

        foreach (var account in accounts.OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            var delta = movement.GetValueOrDefault(account.Id);
            if (delta == 0m)
                continue;
            var section = sectionById[account.Id];
            // Effect on cash: cash accounts show their own movement; every other account
            // shows the negated movement (money out for a debit, money in for a credit).
            var effect = section == SectionCash ? delta : -delta;
            sectionTotals[section] += effect;
            detail.Add(new CashFlowLine(account.Code, masker.Mask(account.Name), section, effect));
        }

        // Lines whose account is not on the chart: a credit is uncategorized income, a
        // debit is an uncategorized asset, same as the trial balance and Schedule C map.
        foreach (var group in lines.Where(l => !accountById.ContainsKey(l.AccountId))
                     .GroupBy(l => l.AccountId))
        {
            var delta = group.Sum(l => l.Amount);
            if (delta == 0m)
                continue;
            var section = delta < 0m ? SectionOperating : SectionWorkingCapital;
            var name = delta < 0m ? "Uncategorized income" : "Uncategorized assets";
            sectionTotals[section] += -delta;
            detail.Add(new CashFlowLine(string.Empty, name, section, -delta));
        }

        var netIncome = sectionTotals[SectionOperating];
        var workingCapital = sectionTotals[SectionWorkingCapital];
        var investing = sectionTotals[SectionInvesting];
        var financing = sectionTotals[SectionFinancing];
        var computed = netIncome + workingCapital + investing + financing;
        var actual = sectionTotals[SectionCash];
        var difference = computed - actual;
        var tiesOut = difference == 0m;

        // TD-082 requirement: a mismatch is always visible, never hidden. With balanced
        // books the sections provably add up to the cash movement, so a non-zero
        // difference means the range's lines do not sum to zero (or an account could not
        // be classified); the message says so in plain words with the real figures.
        string Fmt(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
        string? tieOutError = tiesOut
            ? null
            : $"Tie-out failed: the sections add up to {Fmt(computed)} but the cash accounts moved {Fmt(actual)}, " +
              $"a difference of {Fmt(difference)}. The ledger lines in this range do not balance, or a line's " +
              "account is not on the chart. The report is shown as computed; fix the books before relying on it.";

        var ordered = detail
            .OrderBy(l => Array.IndexOf(SectionOrder, l.Section))
            .ThenBy(l => l.Code, StringComparer.Ordinal)
            .ToList();

        return new CashFlowResult(from, to, netIncome, workingCapital, investing, financing,
            computed, actual, difference, tiesOut, tieOutError, ordered);
    }

    /// <summary>The section rule, first match wins; see the class remark for the full wording.</summary>
    private static string SectionOf(Account account)
    {
        if (account.Kind is AccountKind.Bank)
            return SectionCash;
        if (account.Kind is AccountKind.FixedAsset or AccountKind.AccumulatedDepreciation)
            return SectionInvesting;
        if (account.Kind is AccountKind.Loan or AccountKind.OwnerDraws
            or AccountKind.OwnerContributions or AccountKind.StartingBalances)
            return SectionFinancing;
        // The code/name cash rule fills the gap only when the chart left the kind unset;
        // a seeded kind (for example a loan whose name says "bank") always wins.
        if ((account.Kind is null or AccountKind.NotSure) && IsCashByCodeOrName(account))
            return SectionCash;
        return account.Type switch
        {
            AccountType.Asset or AccountType.Liability => SectionWorkingCapital,
            AccountType.Equity => SectionFinancing,
            _ => SectionOperating,
        };
    }

    /// <summary>The documented cash rule for accounts whose kind is unset.</summary>
    private static bool IsCashByCodeOrName(Account account) =>
        account.Code.StartsWith("10", StringComparison.Ordinal)
        || account.Name.Contains("cash", StringComparison.OrdinalIgnoreCase)
        || account.Name.Contains("bank", StringComparison.OrdinalIgnoreCase)
        || account.Name.Contains("checking", StringComparison.OrdinalIgnoreCase)
        || account.Name.Contains("savings", StringComparison.OrdinalIgnoreCase);
}
