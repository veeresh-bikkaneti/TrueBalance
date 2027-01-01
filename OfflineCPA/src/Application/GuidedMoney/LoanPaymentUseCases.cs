using System.Globalization;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>
/// What the Pay a loan screen sends. <c>PaymentAmount</c> is the bank line; <c>InterestAmount</c> is the part that is interest.
/// The rest is principal and reduces the loan. The loan is one picked liability, or a new one named here.
/// </summary>
public sealed record LoanPaymentInput(DateOnly Date, decimal PaymentAmount, decimal InterestAmount, Guid? LoanAccountId,
    string? NewLoanName, Guid BankAccountId, EntryChoice? Entry, string? InterestAccountCode = null);

/// <summary>The bank accounts, the active liabilities with what is still owed on each, the code a new loan takes next,
/// the default interest account, and the interest accounts the screen can pick from.</summary>
public sealed record LoanPaymentOverview(IReadOnlyList<FlowAccount> BankAccounts, IReadOnlyList<LoanBalance> LoanAccounts,
    string? NextLoanCode, string InterestAccountCode, string InterestAccountName, IReadOnlyList<InterestChoice> InterestAccounts);

/// <summary>A loan the screen can pick. <c>Balance</c> is what is still owed from posted entries, the same figure the sales tax overview shows.</summary>
public sealed record LoanBalance(Guid AccountId, string Code, string Name, decimal Balance);

/// <summary>One interest expense account the screen can pick.</summary>
public sealed record InterestChoice(string Code, string Name);

/// <summary>The Dr/Cr table, and the principal and interest parts the screen shows beside it.</summary>
public sealed record LoanPaymentPreview(EntryPreview Entry, decimal Principal, decimal Interest);

/// <summary>The one plan Preview and Save both use. Save adds the planned accounts only after the checks pass.</summary>
internal sealed record LoanPaymentPlan(MoneyEvent Event, IReadOnlyList<AccountPlan> Planned,
    IReadOnlyDictionary<Guid, Account> Accounts, decimal Principal);

/// <summary>The interest expense accounts a flow can post to. Sole proprietor: 6340 Vehicle Loan Interest, then 6350 Other Interest. S corporation: 5700 Interest.</summary>
public static class InterestLines
{
    public static IReadOnlyList<(string Code, string Name)> Choices(string? chart) => chart switch
    {
        "sole-proprietor" => [("6340", "Vehicle Loan Interest"), ("6350", "Other Interest")],
        "s-corporation" => [("5700", "Interest")],
        _ => throw new LedgerRuleException("Set up your books before you record interest."),
    };

    /// <summary>The default interest account: the last choice, 6350 Other Interest or 5700 Interest.</summary>
    public static (string Code, string Name) For(string? chart) => Choices(chart)[^1];

    /// <summary>The picked code, or the default when null. A code outside this chart's list is refused before anything is added or posted.</summary>
    public static (string Code, string Name) Resolve(string? chart, string? code)
    {
        var choices = Choices(chart);
        if (code is null) return choices[^1];
        foreach (var choice in choices)
            if (choice.Code == code) return choice;
        var list = string.Join(" or ", choices.Select(c => $"{c.Code} {c.Name}"));
        throw new LedgerRuleException($"Pick an interest account from this list: {list}. Nothing was posted.");
    }
}

/// <summary>BG-380: a loan payment is split. Dr loan for the principal, Dr interest for the interest, Cr bank for the whole payment.</summary>
public static class LoanPaymentLines
{
    public const string Source = "loan-payment";
    public const int FirstLoanCode = 2100;
    public const int LastLoanCode = 2199;

    /// <summary>The first code from 2100 to 2199 that no account holds, or null when all are taken. A held code is never reused.</summary>
    public static string? NextFreeCode(IReadOnlyList<Account> accounts)
    {
        var held = accounts.Select(a => a.Code).ToHashSet();
        for (var code = FirstLoanCode; code <= LastLoanCode; code++)
        {
            var text = code.ToString(CultureInfo.InvariantCulture);
            if (!held.Contains(text)) return text;
        }
        return null;
    }

    public static void ValidateFields(LoanPaymentInput input)
    {
        if (input.PaymentAmount <= 0m) throw new LedgerRuleException("Enter the payment, like 450.00.");
        if (input.InterestAmount < 0m) throw new LedgerRuleException("Interest can't be negative.");
        if (input.InterestAmount >= input.PaymentAmount)
            throw new LedgerRuleException("The interest must be less than the payment, so some of it goes to the loan.");
        Money.Validated(input.PaymentAmount);
        Money.Validated(input.InterestAmount);
    }
}

/// <summary>Read side of the Pay a loan screen. Nothing is written here.</summary>
public sealed class GetLoanPayment(ILedgerStore ledger, IBookSettingsStore settings)
{
    public async Task<LoanPaymentOverview> GetAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var chart = (await settings.GetAsync(ct))?.Chart;
        var (code, name) = InterestLines.For(chart);
        var balances = await ledger.GetAccountBalancesAsync(ct);
        return new LoanPaymentOverview(
            accounts.Where(a => a.IsActive && a.Kind == AccountKind.Bank).Select(ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Liability)
                .Select(a => new LoanBalance(a.Id, a.Code, a.Name, GetSalesTaxPayment.OwedOn(balances, a.Id))).ToList(),
            LoanPaymentLines.NextFreeCode(accounts), code, name,
            InterestLines.Choices(chart).Select(c => new InterestChoice(c.Code, c.Name)).ToList());
    }

    private static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);
}

/// <summary>Preview: the same checks and lines as Save, with nothing added or posted.</summary>
public sealed class PreviewLoanPayment(ILedgerStore ledger, IBookSettingsStore settings)
{
    public async Task<LoanPaymentPreview> PreviewAsync(LoanPaymentInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        IReadOnlySet<Guid> willBeAdded = new HashSet<Guid>(plan.Planned.Where(p => p.WillBeAdded).Select(p => p.Account.Id));
        return new LoanPaymentPreview(EntryPreview.Of(plan.Event, plan.Accounts, willBeAdded), plan.Principal, input.InterestAmount);
    }

    /// <summary>Validates the parts, finds or plans the loan and the interest account (planned, not added), and builds the event.</summary>
    internal async Task<LoanPaymentPlan> PlanAsync(LoanPaymentInput input, CancellationToken ct)
    {
        LoanPaymentLines.ValidateFields(input);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = accounts.FirstOrDefault(a => a.Id == input.BankAccountId && a.IsActive && a.Kind == AccountKind.Bank)
            ?? throw new LedgerRuleException("Pick the bank account the payment left from.");
        var loan = input.LoanAccountId is { } loanId
            ? new AccountPlan(accounts.FirstOrDefault(a => a.Id == loanId && a.IsActive && a.Type == AccountType.Liability)
                ?? throw new LedgerRuleException("Pick an active loan account."), false)
            : PlanNewLoan(accounts, input.NewLoanName);

        var (interestCode, interestName) = InterestLines.Resolve((await settings.GetAsync(ct))?.Chart, input.InterestAccountCode);
        var interest = input.InterestAmount > 0m
            ? AccountOnFirstUse.Plan(accounts, interestCode, interestName, AccountType.Expense)
            : null;

        var principal = input.PaymentAmount - input.InterestAmount;
        var lines = new List<EventLine> { new(loan.Account.Id, principal, "Principal") };
        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank, [loan.Account.Id] = loan.Account };
        var planned = new List<AccountPlan> { loan };
        if (interest is not null)
        {
            lines.Add(new EventLine(interest.Account.Id, input.InterestAmount, "Interest"));
            shown[interest.Account.Id] = interest.Account;
            planned.Add(interest);
        }
        var built = new MoneyEvent(LoanPaymentLines.Source, Guid.NewGuid(), input.Date, bank.Id, -input.PaymentAmount, lines,
            "Loan payment", input.Entry ?? new EntryChoice("new"), "payment", loan.Account.Id);
        return new LoanPaymentPlan(built, planned, shown, principal);
    }

    /// <summary>A new loan takes the next free code from 2100 to 2199. A name that already exists as a liability is reused.</summary>
    private static AccountPlan PlanNewLoan(IReadOnlyList<Account> accounts, string? name)
    {
        var loanName = name?.Trim();
        if (string.IsNullOrEmpty(loanName)) throw new LedgerRuleException("Pick a loan account, or name a new one.");
        var code = LoanPaymentLines.NextFreeCode(accounts)
            ?? throw new LedgerRuleException(
                $"Every loan code from {LoanPaymentLines.FirstLoanCode} to {LoanPaymentLines.LastLoanCode} is taken. Nothing was posted.");
        var plan = AccountOnFirstUse.Plan(accounts, code, loanName, AccountType.Liability);
        if (plan.WillBeAdded) plan.Account.Kind = AccountKind.Loan;
        return plan;
    }
}

/// <summary>
/// BG-380 save: one transaction. The lock is checked before any account is added, then the planned accounts are added, then the
/// money is posted through <see cref="MoneyEventPosting"/>. A refusal leaves no account, entry, link or bank-line change.
/// </summary>
public sealed class RecordLoanPayment(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewLoanPayment preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(LoanPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}
