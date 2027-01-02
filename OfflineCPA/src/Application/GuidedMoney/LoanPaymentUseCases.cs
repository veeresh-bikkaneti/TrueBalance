using System.Globalization;
using Application.Imports;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>
/// What the Pay a loan screen sends. <c>PaymentAmount</c> is the bank line; <c>InterestAmount</c> is the part that is interest.
/// The rest is principal and reduces the loan. The loan is one picked liability, or a new one named here. A new loan also needs
/// <c>StartingBalance</c> and <c>Borrowing</c>, so the loan is credited before the payment debits it. Money borrowed this year
/// also needs <c>BorrowedOn</c>, which dates the borrowing entry and the search for an imported deposit. <c>BorrowedAmount</c>
/// is the amount that came in on that deposit; when it is null the starting balance is used.
/// </summary>
public sealed record LoanPaymentInput(DateOnly Date, decimal PaymentAmount, decimal InterestAmount, Guid? LoanAccountId,
    string? NewLoanName, Guid BankAccountId, EntryChoice? Entry, string? InterestAccountCode = null,
    decimal? StartingBalance = null, string? Borrowing = null, EntryChoice? BorrowEntry = null, Guid? BorrowAssetId = null,
    DateOnly? BorrowedOn = null, decimal? BorrowedAmount = null);

/// <summary>The bank accounts, the active liabilities with what is still owed on each, the code a new loan takes next,
/// the default interest account, the interest accounts the screen can pick from, and the asset accounts a loan can have paid for.</summary>
public sealed record LoanPaymentOverview(IReadOnlyList<FlowAccount> BankAccounts, IReadOnlyList<LoanBalance> LoanAccounts,
    string? NextLoanCode, string InterestAccountCode, string InterestAccountName, IReadOnlyList<InterestChoice> InterestAccounts,
    IReadOnlyList<FlowAccount> AssetAccounts);

/// <summary>A loan the screen can pick. <c>Balance</c> is what is still owed from posted entries, the same figure the sales tax overview shows.</summary>
public sealed record LoanBalance(Guid AccountId, string Code, string Name, decimal Balance);

/// <summary>One interest expense account the screen can pick.</summary>
public sealed record InterestChoice(string Code, string Name);

/// <summary>A booked asset entry the "Asset it paid for" choice can link. <c>Name</c> is the entry's memo.</summary>
public sealed record BookedAsset(Guid EntryId, DateOnly Date, string Name, decimal Amount);

/// <summary>The Dr/Cr table, and the principal and interest parts the screen shows beside it. <c>Borrowing</c> is the table for
/// the new loan's starting balance, or null when the loan already exists.</summary>
public sealed record LoanPaymentPreview(EntryPreview Entry, decimal Principal, decimal Interest, EntryPreview? Borrowing = null);

/// <summary>The one plan Preview and Save both use. Save adds the planned accounts only after the checks pass.</summary>
internal sealed record LoanPaymentPlan(MoneyEvent Event, IReadOnlyList<AccountPlan> Planned,
    IReadOnlyDictionary<Guid, Account> Accounts, decimal Principal, MoneyEvent? Borrowing = null);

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

/// <summary>BG-380: a loan payment is split. Dr loan for the principal, Dr interest for the interest, Cr bank for the whole payment.
/// A new loan is first credited for the balance it started with, so 2100 never shows a debit balance.</summary>
public static class LoanPaymentLines
{
    public const string Source = "loan-payment";
    public const string BorrowSource = "loan-borrowing";
    public const string BeforeBooks = "before";
    public const string IntoBank = "bank";
    public const string ForAsset = "asset";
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
            InterestLines.Choices(chart).Select(c => new InterestChoice(c.Code, c.Name)).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Asset && a.Kind != AccountKind.Bank).Select(ToFlow).ToList());
    }

    /// <summary>
    /// Booked asset entries the screen can link: same asset, same amount, within the deposit search's date window, nearest first.
    /// Unlike the bank-line search, an entry already paid from a bank line is still listed, so the screen can show the refusal.
    /// </summary>
    public async Task<IReadOnlyList<BookedAsset>> BookedAssetsAsync(Guid assetAccountId, decimal amount, DateOnly date,
        CancellationToken ct = default)
    {
        var window = Application.Expenses.ExpenseMatcher.DateWindowDays;
        var lines = await ledger.GetLedgerLinesAsync(date.AddDays(-window), date.AddDays(window), ct);
        return lines.Where(l => l.AccountId == assetAccountId && l.Amount == amount && l.Status == JournalEntryStatus.Posted
                && l.ReversesEntryId is null)
            .DistinctBy(l => l.EntryId)
            .OrderBy(l => Math.Abs(l.Date.DayNumber - date.DayNumber)).ThenBy(l => l.EntryId)
            .Select(l => new BookedAsset(l.EntryId, l.Date, l.Memo, l.Amount))
            .ToList();
    }

    private static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);
}

/// <summary>Preview: the same checks and lines as Save, with nothing added or posted.</summary>
public sealed class PreviewLoanPayment(ILedgerStore ledger, IBookSettingsStore settings, IImportStore imports, IExpenseStore expenses)
{
    public async Task<LoanPaymentPreview> PreviewAsync(LoanPaymentInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        IReadOnlySet<Guid> willBeAdded = new HashSet<Guid>(plan.Planned.Where(p => p.WillBeAdded).Select(p => p.Account.Id));
        var borrowing = plan.Borrowing is { } b ? EntryPreview.Of(b, plan.Accounts, willBeAdded) : null;
        return new LoanPaymentPreview(EntryPreview.Of(plan.Event, plan.Accounts, willBeAdded), plan.Principal, input.InterestAmount, borrowing);
    }

    /// <summary>Validates the parts, finds or plans the loan and the interest account (planned, not added), and builds the events.</summary>
    internal async Task<LoanPaymentPlan> PlanAsync(LoanPaymentInput input, CancellationToken ct)
    {
        LoanPaymentLines.ValidateFields(input);
        var accounts = await ledger.GetAccountsAsync(ct);
        var books = await settings.GetAsync(ct);
        var bank = accounts.FirstOrDefault(a => a.Id == input.BankAccountId && a.IsActive && a.Kind == AccountKind.Bank)
            ?? throw new LedgerRuleException("Pick the bank account the payment left from.");
        var newLoan = input.LoanAccountId is null;
        if (!newLoan && input.Borrowing is not null)
            throw new LedgerRuleException("Borrowing is only recorded for a new loan. Nothing was posted.");
        var loan = input.LoanAccountId is { } loanId
            ? new AccountPlan(accounts.FirstOrDefault(a => a.Id == loanId && a.IsActive && a.Type == AccountType.Liability)
                ?? throw new LedgerRuleException("Pick an active loan account."), false)
            : PlanNewLoan(accounts, input.NewLoanName);

        var (interestCode, interestName) = InterestLines.Resolve(books?.Chart, input.InterestAccountCode);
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

        MoneyEvent? borrowing = null;
        if (newLoan)
        {
            if (input.Borrowing == LoanPaymentLines.ForAsset) await RefuseBankLinePurchaseAsync(input.BorrowEntry, ct);
            var (borrowEvent, other) = PlanBorrowing(input, loan.Account.Id, bank, accounts, books?.Chart, books?.TaxYear, principal);
            borrowing = borrowEvent;
            shown[other.Id] = other;
        }
        return new LoanPaymentPlan(built, planned, shown, principal, borrowing);
    }

    /// <summary>
    /// An asset already booked from an imported bank line is not linked here: the link would move the bank's money onto the loan,
    /// so the bank would drift from the statement. Looks at the same imported rows the deposit search reads, and also a hand entry
    /// that a statement line was later matched to.
    /// </summary>
    private async Task RefuseBankLinePurchaseAsync(EntryChoice? choice, CancellationToken ct)
    {
        if (choice is not { Mode: "existing", EntryId: { } picked }) return;
        var (rows, _, _, _) = await TransferGuard.LoadAsync(imports, ledger, expenses, ct);
        if (rows.Any(r => r.Status == StagedRowStatus.Posted && (r.Id == picked || r.JournalEntryId == picked)))
            throw new LedgerRuleException(
                "That asset's purchase was paid from an imported bank line, so it can't be linked here. Pick \"This year, and the money came into a bank account\" instead. Nothing was posted.");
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

    /// <summary>
    /// The borrowing entry that credits the new loan with its starting balance. Checks the balance is at least the principal of
    /// this payment, and builds the entry for the picked choice. Returns the other side's account so the preview can show it.
    /// </summary>
    private static (MoneyEvent Event, Account Other) PlanBorrowing(LoanPaymentInput input, Guid loanId, Account bank,
        IReadOnlyList<Account> accounts, string? chart, int? taxYear, decimal principal)
    {
        if (input.StartingBalance is not { } balance || balance <= 0m)
            throw new LedgerRuleException("Enter the balance before this payment, from your lender's statement.");
        Money.Validated(balance);
        if (balance < principal)
            throw new LedgerRuleException(
                $"The balance can't be less than the ${principal.ToString("N2", CultureInfo.InvariantCulture)} principal in this payment.");

        switch (input.Borrowing)
        {
            case LoanPaymentLines.BeforeBooks:
            {
                var code = chart is null ? null : PostOpeningBalances.EquityCodeFor(chart);
                var equity = accounts.FirstOrDefault(a => a.IsActive && a.Code == code)
                    ?? throw new LedgerRuleException("Your starting balances account is not in this chart. Nothing was posted.");
                var year = taxYear ?? throw new LedgerRuleException("Set up your books before you record a loan.");
                var openingDate = new DateOnly(year, 1, 1).AddDays(-1);
                var opening = new MoneyEvent(LoanPaymentLines.BorrowSource, Guid.NewGuid(), openingDate, equity.Id, balance,
                    [new EventLine(loanId, -balance, "Starting balance")], "Loan owed when the books started",
                    new EntryChoice("new"), "balance", loanId);
                return (opening, equity);
            }
            case LoanPaymentLines.IntoBank:
            {
                var borrowedOn = BorrowedOn(input, taxYear);
                if (input.BorrowEntry is null)
                    throw new LedgerRuleException("Say how to record the loan deposit: post a new entry, or use the bank line already imported.");
                var amount = input.BorrowedAmount ?? balance;
                if (amount <= 0m) throw new LedgerRuleException("The amount borrowed must be more than zero.");
                Money.Validated(amount);
                if (amount < principal)
                    throw new LedgerRuleException("The amount borrowed can't be less than the principal in this payment. Nothing was posted.");
                var deposit = new MoneyEvent(LoanPaymentLines.BorrowSource, Guid.NewGuid(), borrowedOn, bank.Id, amount,
                    [new EventLine(loanId, -amount, "Loan received")], "Loan received", input.BorrowEntry, "deposit", loanId);
                return (deposit, bank);
            }
            case LoanPaymentLines.ForAsset:
            {
                var assetId = input.BorrowAssetId ?? throw new LedgerRuleException("Pick the asset the loan paid for.");
                var asset = accounts.FirstOrDefault(a => a.Id == assetId && a.IsActive && a.Type == AccountType.Asset && a.Kind != AccountKind.Bank)
                    ?? throw new LedgerRuleException("Pick an active asset account, like equipment.");
                var purchase = new MoneyEvent(LoanPaymentLines.BorrowSource, Guid.NewGuid(), BorrowedOn(input, taxYear), asset.Id, balance,
                    [new EventLine(loanId, -balance, "Loan")], "Loan for an asset", input.BorrowEntry ?? new EntryChoice("new"), "purchase", loanId);
                return (purchase, asset);
            }
            default:
                throw new LedgerRuleException(
                    "Say when you borrowed it: before these books started, this year into a bank account, or this year for something it paid for.");
        }
    }

    /// <summary>The date of a loan taken this year: given, not after the payment, and inside the books' tax year.</summary>
    private static DateOnly BorrowedOn(LoanPaymentInput input, int? taxYear)
    {
        var year = taxYear ?? throw new LedgerRuleException("Set up your books before you record a loan.");
        var date = input.BorrowedOn ?? throw new LedgerRuleException("Enter the date you borrowed it.");
        if (date > input.Date) throw new LedgerRuleException("The date borrowed can't be after the payment date.");
        if (date.Year != year)
            throw new LedgerRuleException(
                $"The date borrowed must be in {year}. If you borrowed it earlier, pick Before these books started.");
        return date;
    }
}

/// <summary>
/// BG-380 save: one transaction. The lock is checked before any account is added, then the planned accounts are added, then the
/// borrowing (for a new loan) and the payment are posted through <see cref="MoneyEventPosting"/>. A refusal leaves no account,
/// entry, link or bank-line change.
/// </summary>
public sealed class RecordLoanPayment(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewLoanPayment preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(LoanPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        if (plan.Borrowing is { } borrowing) await ledger.EnsureOpenForDateAsync(borrowing.Date, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        if (plan.Borrowing is { } toPost) await posting.RecordAsync(toPost, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}
