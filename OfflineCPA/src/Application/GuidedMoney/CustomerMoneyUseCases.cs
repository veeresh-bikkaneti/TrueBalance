using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>
/// What the Bounced payment screen sends. <c>OriginalEntryId</c> is the posted deposit that bounced; its amount and bank
/// account must match. <c>SalesAccountId</c> is set when the payment was booked as income: that income is taken back out.
/// Null means the payment paid an invoice, so Accounts Receivable is owed again. <c>FeeAccountId</c> is the expense account
/// the returned-item fee posts to, picked from the chart.
/// </summary>
public sealed record BouncedPaymentInput(DateOnly Date, string Customer, decimal Amount, decimal BankFee, Guid? SalesAccountId,
    Guid? FeeAccountId, Guid BankAccountId, EntryChoice? Entry, Guid? OriginalEntryId);

/// <summary>What the Mark as earned screen sends: the held deposit, the day the work was done, and the income account it goes to.</summary>
public sealed record DepositEarnedInput(DateOnly Date, Guid DepositEntryId, Guid SalesAccountId);

/// <summary>What the Won, money returned screen sends. <c>ChargebackEntryId</c> is the open chargeback; the bank line is the money back.</summary>
public sealed record ChargebackWonInput(DateOnly Date, Guid ChargebackEntryId, Guid BankAccountId, EntryChoice? Entry);

/// <summary>A posted money-in entry on a bank or card account that has not bounced yet. <c>Held</c> is true for a deposit still held in 2500.</summary>
public sealed record BounceCandidate(Guid EntryId, DateOnly Date, decimal Amount, string Memo, FlowAccount BankAccount, bool Held);

/// <summary>A customer deposit still held in 2500 and not yet earned. <c>Customer</c> is read back from the deposit's memo.</summary>
public sealed record HeldDeposit(Guid EntryId, DateOnly Date, string Customer, string Memo, decimal Amount);

/// <summary>A chargeback not yet won. <c>Amount</c> is the disputed sale posted to 4900, without the fee.</summary>
public sealed record OpenChargeback(Guid EntryId, DateOnly Date, string Memo, decimal Amount);

/// <summary>The bank, income and expense accounts the customer screens pick from, and the records each follow-up can pick.</summary>
public sealed record CustomerMoneyOverview(IReadOnlyList<FlowAccount> BankAccounts, IReadOnlyList<FlowAccount> IncomeAccounts,
    IReadOnlyList<FlowAccount> ExpenseAccounts, IReadOnlyList<BounceCandidate> BounceCandidates,
    IReadOnlyList<HeldDeposit> HeldDeposits, IReadOnlyList<OpenChargeback> OpenChargebacks);

/// <summary>The Dr/Cr table the screen shows before Save. Nothing is added or posted.</summary>
public sealed record CustomerMoneyPreview(EntryPreview Entry);

/// <summary>The one plan Preview and Save both use. Save adds the planned accounts only after the checks pass.</summary>
internal sealed record CustomerMoneyPlan(MoneyEvent Event, IReadOnlyList<AccountPlan> Planned, IReadOnlyDictionary<Guid, Account> Accounts);

/// <summary>BG-378: checks and account lookups shared by the customer cases.</summary>
internal static class CustomerMoneyRules
{
    public const string ReceivableCode = "1100";
    public const string ReceivableName = "Accounts Receivable";
    public const string ReturnsCode = "4900";
    public const string ReturnsName = "Sales Returns and Allowances";
    public const string DepositCode = "2500";
    public const string DepositName = "Customer Deposits";
    public const string DepositMemoPrefix = "Deposit from ";

    /// <summary>Record kinds. A follow-up's link points its SourceId at the record it follows up, so the check is one lookup.</summary>
    public const string DepositSource = "customer-deposit";
    public const string DepositEarnedSource = "customer-deposit-earned";
    public const string BouncedSource = "bounced-payment";
    public const string ChargebackSource = "customer-chargeback";
    public const string ChargebackWonSource = "chargeback-won";

    public static void ValidateCustomer(string customer)
    {
        if (string.IsNullOrWhiteSpace(customer)) throw new LedgerRuleException("Name the customer.");
        if (customer.Trim().Length > 60) throw new LedgerRuleException("Keep the name under 60 characters.");
    }

    public static void ValidateAmounts(decimal amount, decimal fee)
    {
        if (amount <= 0m) throw new LedgerRuleException("Enter the amount, like 500.00.");
        if (fee < 0m) throw new LedgerRuleException("A fee can't be negative.");
        Money.Validated(amount);
        Money.Validated(fee);
    }

    public static Account Bank(IReadOnlyList<Account> accounts, Guid id) =>
        accounts.FirstOrDefault(a => a.Id == id && a.IsActive && a.Kind is (AccountKind.Bank or AccountKind.CreditCard))
        ?? throw new LedgerRuleException("Pick the bank or card account the money moved through.");

    public static Account Active(IReadOnlyList<Account> accounts, Guid? id, AccountType type, string refusal) =>
        accounts.FirstOrDefault(a => a.Id == id && a.IsActive && a.Type == type) ?? throw new LedgerRuleException(refusal);

    /// <summary>The active 2500 Customer Deposits liability. A held deposit always has it, since the deposit created it.</summary>
    public static Account HeldAccount(IReadOnlyList<Account> accounts) =>
        accounts.FirstOrDefault(a => a.IsActive && a.Code == DepositCode && a.Type == AccountType.Liability)
        ?? throw new LedgerRuleException("Customer Deposits (2500) is not in the chart.");

    public static IReadOnlySet<Guid> WillBeAdded(IEnumerable<AccountPlan> planned) =>
        new HashSet<Guid>(planned.Where(p => p.WillBeAdded).Select(p => p.Account.Id));

    internal static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);

    /// <summary>The customer name the deposit memo was written with. Memos without the prefix are returned as they are.</summary>
    public static string CustomerFromDepositMemo(string memo) =>
        memo.StartsWith(DepositMemoPrefix, StringComparison.Ordinal) ? memo[DepositMemoPrefix.Length..] : memo;

    /// <summary>Held deposits: a live deposit whose bank line is still money in, and that no deposit-earned follow-up has taken.</summary>
    public static async Task<IReadOnlyList<HeldDeposit>> HeldDepositsAsync(FlowEntryReads entries, CancellationToken ct)
    {
        var deposits = await entries.LivePostedEntryIdsAsync(DepositSource, ct);
        var earned = await entries.LiveSourceIdsAsync(DepositEarnedSource, ct);
        var bounced = await entries.LiveSourceIdsAsync(BouncedSource, ct);
        return (await entries.LiveLinesAsync(ct))
            .Where(l => l.Amount > 0m && deposits.Contains(l.EntryId) && !earned.Contains(l.EntryId) && !bounced.Contains(l.EntryId))
            .OrderByDescending(l => l.Date).ThenBy(l => l.EntryId)
            .Select(l => new HeldDeposit(l.EntryId, l.Date, CustomerFromDepositMemo(l.Memo), l.Memo, l.Amount))
            .ToList();
    }

    /// <summary>Money-in lines on bank or card accounts that no bounced-payment follow-up has taken yet.</summary>
    public static async Task<IReadOnlyList<BounceCandidate>> BounceCandidatesAsync(ILedgerStore ledger, FlowEntryReads entries,
        CancellationToken ct)
    {
        var banks = (await ledger.GetAccountsAsync(ct))
            .Where(a => a.IsActive && a.Kind is (AccountKind.Bank or AccountKind.CreditCard)).ToDictionary(a => a.Id);
        var bounced = await entries.LiveSourceIdsAsync(BouncedSource, ct);
        var held = (await HeldDepositsAsync(entries, ct)).Select(d => d.EntryId).ToHashSet();
        return (await entries.LiveLinesAsync(ct))
            .Where(l => l.Amount > 0m && banks.ContainsKey(l.AccountId) && !bounced.Contains(l.EntryId))
            .OrderByDescending(l => l.Date).ThenBy(l => l.EntryId)
            .Select(l => new BounceCandidate(l.EntryId, l.Date, l.Amount, l.Memo, ToFlow(banks[l.AccountId]), held.Contains(l.EntryId)))
            .ToList();
    }

    /// <summary>Live chargebacks whose 4900 line is the disputed sale, and that no chargeback-won follow-up has taken.</summary>
    public static async Task<IReadOnlyList<OpenChargeback>> OpenChargebacksAsync(ILedgerStore ledger, FlowEntryReads entries,
        CancellationToken ct)
    {
        var returns = (await ledger.GetAccountsAsync(ct)).FirstOrDefault(a => a.Code == ReturnsCode);
        if (returns is null) return Array.Empty<OpenChargeback>();
        var charges = await entries.LivePostedEntryIdsAsync(ChargebackSource, ct);
        var won = await entries.LiveSourceIdsAsync(ChargebackWonSource, ct);
        return (await entries.LiveLinesAsync(ct))
            .Where(l => l.AccountId == returns.Id && l.Amount > 0m && charges.Contains(l.EntryId) && !won.Contains(l.EntryId))
            .OrderByDescending(l => l.Date).ThenBy(l => l.EntryId)
            .Select(l => new OpenChargeback(l.EntryId, l.Date, l.Memo, l.Amount))
            .ToList();
    }
}

/// <summary>Read side of the customer money screens. Nothing is written here.</summary>
public sealed class GetCustomerMoney(ILedgerStore ledger, FlowEntryReads entries)
{
    public async Task<CustomerMoneyOverview> GetAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        return new CustomerMoneyOverview(
            accounts.Where(a => a.IsActive && a.Kind is (AccountKind.Bank or AccountKind.CreditCard)).Select(CustomerMoneyRules.ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Revenue).Select(CustomerMoneyRules.ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Expense).Select(CustomerMoneyRules.ToFlow).ToList(),
            await CustomerMoneyRules.BounceCandidatesAsync(ledger, entries, ct),
            await CustomerMoneyRules.HeldDepositsAsync(entries, ct),
            await CustomerMoneyRules.OpenChargebacksAsync(ledger, entries, ct));
    }
}

/// <summary>
/// Bounced payment: the bank took back money the customer paid. Dr Accounts Receivable (or the income account the payment was
/// booked to), Dr the fee expense, Cr the bank for the total. Income only goes down, never up. The follow-up links to the
/// deposit it bounces, so that deposit can bounce only once, and not after its entry is reversed.
/// </summary>
public sealed class PreviewBouncedPayment(ILedgerStore ledger, AccountOnFirstUse accountsOnFirstUse, FlowEntryReads entries)
{
    public async Task<CustomerMoneyPreview> PreviewAsync(BouncedPaymentInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CustomerMoneyPreview(EntryPreview.Of(plan.Event, plan.Accounts, CustomerMoneyRules.WillBeAdded(plan.Planned)));
    }

    /// <summary>Validates the input, finds or plans the accounts (nothing is added here), and builds the event.</summary>
    internal async Task<CustomerMoneyPlan> PlanAsync(BouncedPaymentInput input, CancellationToken ct)
    {
        CustomerMoneyRules.ValidateCustomer(input.Customer);
        CustomerMoneyRules.ValidateAmounts(input.Amount, input.BankFee);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = CustomerMoneyRules.Bank(accounts, input.BankAccountId);
        var original = input.OriginalEntryId is { } originalId
            ? (await CustomerMoneyRules.BounceCandidatesAsync(ledger, entries, ct)).FirstOrDefault(c => c.EntryId == originalId)
            : null;
        if (original is null) throw new LedgerRuleException("Choose the deposit that bounced.");
        if (original.Amount != input.Amount || original.BankAccount.AccountId != input.BankAccountId)
            throw new LedgerRuleException("The amount and bank account must match the deposit that bounced.");

        // A held deposit goes back to 2500 and never touches receivable or income. Any other payment keeps the old rules.
        var customer = input.Customer.Trim();
        var planned = new List<AccountPlan>();
        Account debitAccount;
        string debitMemo;
        if (original.Held)
        {
            debitAccount = CustomerMoneyRules.HeldAccount(accounts);
            debitMemo = "Held deposit returned";
        }
        else
        {
            var debit = input.SalesAccountId is { } sales
                ? new AccountPlan(CustomerMoneyRules.Active(accounts, sales, AccountType.Revenue,
                    "Pick the income account the payment was booked to."), false)
                : AccountOnFirstUse.Plan(accounts, CustomerMoneyRules.ReceivableCode, CustomerMoneyRules.ReceivableName, AccountType.Asset);
            if (debit.WillBeAdded) debit.Account.Kind = AccountKind.Receivable;
            planned.Add(debit);
            debitAccount = debit.Account;
            debitMemo = input.SalesAccountId is null
                ? $"{customer} payment returned, invoice owed again"
                : "Sale taken back out of income";
        }
        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank, [debitAccount.Id] = debitAccount };
        var lines = new List<EventLine> { new(debitAccount.Id, input.Amount, debitMemo) };
        if (input.BankFee > 0m)
        {
            var feeAccount = CustomerMoneyRules.Active(accounts, input.FeeAccountId ?? throw new LedgerRuleException(
                "Pick the expense account the returned item fee posts to."), AccountType.Expense,
                "Pick an active expense account for the returned item fee.");
            lines.Add(new EventLine(feeAccount.Id, input.BankFee, "Returned item fee"));
            shown[feeAccount.Id] = feeAccount;
        }

        var built = new MoneyEvent(CustomerMoneyRules.BouncedSource, original.EntryId, input.Date, bank.Id,
            -(input.Amount + input.BankFee), lines, $"{customer} payment returned", input.Entry ?? new EntryChoice("new"), "payment",
            debitAccount.Id);
        return new CustomerMoneyPlan(built, planned, shown);
    }
}

/// <summary>
/// BG-378 save: one transaction. The lock is checked first, then the planned accounts are added, then the money is posted
/// through <see cref="MoneyEventPosting"/>. A refusal leaves no account, entry, link or bank-line change.
/// </summary>
public sealed class RecordBouncedPayment(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewBouncedPayment preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(BouncedPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}

/// <summary>What the Refund screen sends. <c>Amount</c> is the whole refund; <c>SalesTax</c> is the part of it that was sales tax.</summary>
public sealed record RefundInput(DateOnly Date, string Customer, decimal Amount, decimal SalesTax, Guid BankAccountId, EntryChoice? Entry);

/// <summary>
/// BG-378 refund: Dr 4900 Sales Returns and Allowances (the refund less its tax), Dr 2260 Sales Tax Payable (the tax part),
/// Cr the bank for the whole refund. A return lowers income; it is never added to it.
/// </summary>
public sealed class PreviewRefund(ILedgerStore ledger, AccountOnFirstUse accountsOnFirstUse)
{
    public async Task<CustomerMoneyPreview> PreviewAsync(RefundInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CustomerMoneyPreview(EntryPreview.Of(plan.Event, plan.Accounts, CustomerMoneyRules.WillBeAdded(plan.Planned)));
    }

    /// <summary>Validates the amounts, finds or plans the accounts (nothing is added here), and builds the event.</summary>
    internal async Task<CustomerMoneyPlan> PlanAsync(RefundInput input, CancellationToken ct)
    {
        CustomerMoneyRules.ValidateCustomer(input.Customer);
        if (input.Amount <= 0m) throw new LedgerRuleException("Enter the refund, like 129.60.");
        if (input.SalesTax < 0m) throw new LedgerRuleException("Sales tax can't be negative.");
        if (input.SalesTax > input.Amount) throw new LedgerRuleException("Sales tax can't be more than the refund.");
        Money.Validated(input.Amount);
        Money.Validated(input.SalesTax);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = CustomerMoneyRules.Bank(accounts, input.BankAccountId);
        var returns = AccountOnFirstUse.Plan(accounts, CustomerMoneyRules.ReturnsCode, CustomerMoneyRules.ReturnsName, AccountType.Revenue);
        var tax = AccountOnFirstUse.Plan(accounts, SalesTaxPaymentLines.Code, SalesTaxPaymentLines.Name, AccountType.Liability);

        var customer = input.Customer.Trim();
        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank };
        var planned = new List<AccountPlan>();
        var lines = new List<EventLine>();
        var net = input.Amount - input.SalesTax;
        if (net > 0m)
        {
            planned.Add(returns);
            shown[returns.Account.Id] = returns.Account;
            lines.Add(new EventLine(returns.Account.Id, net, $"Refund to {customer}"));
        }
        if (input.SalesTax > 0m)
        {
            planned.Add(tax);
            shown[tax.Account.Id] = tax.Account;
            lines.Add(new EventLine(tax.Account.Id, input.SalesTax, "Sales tax refunded"));
        }

        var built = new MoneyEvent("customer-refund", Guid.NewGuid(), input.Date, bank.Id, -input.Amount, lines,
            $"{customer} refund", input.Entry ?? new EntryChoice("new"), "refund", lines[0].AccountId);
        return new CustomerMoneyPlan(built, planned, shown);
    }
}

/// <summary>BG-378 refund save: the same one-transaction order as the other flows. A refusal posts nothing.</summary>
public sealed class RecordRefund(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewRefund preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(RefundInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}

/// <summary>What the Chargeback screen sends: the card processor took back a sale. <c>Fee</c> is the dispute fee.</summary>
public sealed record ChargebackInput(DateOnly Date, string? Description, decimal Amount, decimal Fee, Guid? FeeAccountId,
    Guid BankAccountId, EntryChoice? Entry);

/// <summary>
/// BG-378 chargeback: Dr 4900 Sales Returns and Allowances (the disputed sale), Dr the fee expense, Cr the bank for both.
/// The sale leaves income once; the fee is an expense. Nothing is added to income.
/// </summary>
public sealed class PreviewChargeback(ILedgerStore ledger)
{
    public async Task<CustomerMoneyPreview> PreviewAsync(ChargebackInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CustomerMoneyPreview(EntryPreview.Of(plan.Event, plan.Accounts, CustomerMoneyRules.WillBeAdded(plan.Planned)));
    }

    /// <summary>Validates the input, finds or plans the accounts (nothing is added here), and builds the event.</summary>
    internal async Task<CustomerMoneyPlan> PlanAsync(ChargebackInput input, CancellationToken ct)
    {
        CustomerMoneyRules.ValidateAmounts(input.Amount, input.Fee);
        var memo = string.IsNullOrWhiteSpace(input.Description) ? "Card chargeback" : input.Description.Trim();
        if (memo.Length > 60) throw new LedgerRuleException("Keep the description under 60 characters.");
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = CustomerMoneyRules.Bank(accounts, input.BankAccountId);
        var returns = AccountOnFirstUse.Plan(accounts, CustomerMoneyRules.ReturnsCode, CustomerMoneyRules.ReturnsName, AccountType.Revenue);

        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank, [returns.Account.Id] = returns.Account };
        var lines = new List<EventLine> { new(returns.Account.Id, input.Amount, memo) };
        if (input.Fee > 0m)
        {
            var feeAccount = CustomerMoneyRules.Active(accounts, input.FeeAccountId ?? throw new LedgerRuleException(
                "Pick the expense account the chargeback fee posts to."), AccountType.Expense,
                "Pick an active expense account for the chargeback fee.");
            shown[feeAccount.Id] = feeAccount;
            lines.Add(new EventLine(feeAccount.Id, input.Fee, "Chargeback fee"));
        }

        var built = new MoneyEvent("customer-chargeback", Guid.NewGuid(), input.Date, bank.Id, -(input.Amount + input.Fee), lines,
            memo, input.Entry ?? new EntryChoice("new"), "chargeback", returns.Account.Id);
        return new CustomerMoneyPlan(built, new List<AccountPlan> { returns }, shown);
    }
}

/// <summary>BG-378 chargeback save: the same one-transaction order as the other flows. A refusal posts nothing.</summary>
public sealed class RecordChargeback(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewChargeback preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(ChargebackInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}

/// <summary>
/// Won, money returned: the card processor gave back a disputed sale. Dr bank, Cr 4900 Sales Returns and Allowances for the
/// disputed sale only (the fee is not in it). Works once per chargeback; available again after this entry is reversed.
/// </summary>
public sealed class PreviewChargebackWon(ILedgerStore ledger, FlowEntryReads entries)
{
    public async Task<CustomerMoneyPreview> PreviewAsync(ChargebackWonInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CustomerMoneyPreview(EntryPreview.Of(plan.Event, plan.Accounts, CustomerMoneyRules.WillBeAdded(plan.Planned)));
    }

    internal async Task<CustomerMoneyPlan> PlanAsync(ChargebackWonInput input, CancellationToken ct)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = CustomerMoneyRules.Bank(accounts, input.BankAccountId);
        var chargeback = (await CustomerMoneyRules.OpenChargebacksAsync(ledger, entries, ct))
            .FirstOrDefault(c => c.EntryId == input.ChargebackEntryId)
            ?? throw new LedgerRuleException("Choose a chargeback that is still open.");
        var returns = accounts.FirstOrDefault(a => a.Code == CustomerMoneyRules.ReturnsCode)
            ?? throw new LedgerRuleException("Sales Returns and Allowances (4900) is not in the chart.");

        var memo = "Chargeback won, money returned";
        var built = new MoneyEvent(CustomerMoneyRules.ChargebackWonSource, chargeback.EntryId, input.Date, bank.Id, chargeback.Amount,
            new[] { new EventLine(returns.Id, -chargeback.Amount, null) }, memo, input.Entry ?? new EntryChoice("new"), "chargeback",
            returns.Id);
        return new CustomerMoneyPlan(built, new List<AccountPlan>(),
            new Dictionary<Guid, Account> { [bank.Id] = bank, [returns.Id] = returns });
    }
}

/// <summary>BG-380 chargeback-won save: one transaction through <see cref="MoneyEventPosting"/>. A refusal posts nothing.</summary>
public sealed class RecordChargebackWon(ILedgerStore ledger, IBookLinkStore links, PreviewChargebackWon preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(ChargebackWonInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}

/// <summary>What the Customer deposit screen sends. The money is held as a liability until the work is done.</summary>
public sealed record DepositInput(DateOnly Date, string Customer, decimal Amount, Guid BankAccountId, EntryChoice? Entry);

/// <summary>
/// BG-378 customer deposit held: Dr the bank, Cr 2500 Customer Deposits. The money is not income yet. 2500 is added on first
/// use; a user's own 2500 with another name or type is refused, never changed.
/// </summary>
public sealed class PreviewCustomerDeposit(ILedgerStore ledger)
{
    public async Task<CustomerMoneyPreview> PreviewAsync(DepositInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CustomerMoneyPreview(EntryPreview.Of(plan.Event, plan.Accounts, CustomerMoneyRules.WillBeAdded(plan.Planned)));
    }

    /// <summary>Validates the amount, finds or plans the deposit account (nothing is added here), and builds the event.</summary>
    internal async Task<CustomerMoneyPlan> PlanAsync(DepositInput input, CancellationToken ct)
    {
        CustomerMoneyRules.ValidateCustomer(input.Customer);
        if (input.Amount <= 0m) throw new LedgerRuleException("Enter the deposit, like 1000.00.");
        Money.Validated(input.Amount);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = CustomerMoneyRules.Bank(accounts, input.BankAccountId);
        var held = AccountOnFirstUse.Plan(accounts, CustomerMoneyRules.DepositCode, CustomerMoneyRules.DepositName, AccountType.Liability);

        var built = new MoneyEvent(CustomerMoneyRules.DepositSource, Guid.NewGuid(), input.Date, bank.Id, input.Amount,
            new[] { new EventLine(held.Account.Id, -input.Amount, "Held until the work is done") },
            $"{CustomerMoneyRules.DepositMemoPrefix}{input.Customer.Trim()}", input.Entry ?? new EntryChoice("new"), "deposit",
            held.Account.Id);
        return new CustomerMoneyPlan(built, new List<AccountPlan> { held },
            new Dictionary<Guid, Account> { [bank.Id] = bank, [held.Account.Id] = held.Account });
    }
}

/// <summary>BG-378 deposit save: the same one-transaction order as the other flows. A refusal posts nothing.</summary>
public sealed class RecordCustomerDeposit(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewCustomerDeposit preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(DepositInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}

/// <summary>
/// Mark as earned: a held deposit becomes income. Dr 2500 Customer Deposits, Cr the income account, for the whole deposit.
/// No bank movement. Works once per deposit; available again after this entry is reversed.
/// </summary>
public sealed class PreviewDepositEarned(ILedgerStore ledger, FlowEntryReads entries)
{
    public async Task<CustomerMoneyPreview> PreviewAsync(DepositEarnedInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CustomerMoneyPreview(EntryPreview.Of(plan.Event, plan.Accounts, CustomerMoneyRules.WillBeAdded(plan.Planned)));
    }

    internal async Task<CustomerMoneyPlan> PlanAsync(DepositEarnedInput input, CancellationToken ct)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var deposit = (await CustomerMoneyRules.HeldDepositsAsync(entries, ct)).FirstOrDefault(d => d.EntryId == input.DepositEntryId)
            ?? throw new LedgerRuleException("Choose a customer deposit that is still held.");
        var held = CustomerMoneyRules.HeldAccount(accounts);
        var income = CustomerMoneyRules.Active(accounts, input.SalesAccountId, AccountType.Revenue,
            "Pick the income account the work is booked to.");

        var built = new MoneyEvent(CustomerMoneyRules.DepositEarnedSource, deposit.EntryId, input.Date, held.Id, deposit.Amount,
            new[] { new EventLine(income.Id, -deposit.Amount, null) }, $"{deposit.Customer} work done", new EntryChoice("new"), "deposit",
            income.Id);
        return new CustomerMoneyPlan(built, new List<AccountPlan>(),
            new Dictionary<Guid, Account> { [held.Id] = held, [income.Id] = income });
    }
}

/// <summary>BG-378 deposit-earned save: one transaction through <see cref="MoneyEventPosting"/>. A refusal posts nothing.</summary>
public sealed class RecordDepositEarned(ILedgerStore ledger, IBookLinkStore links, PreviewDepositEarned preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(DepositEarnedInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}
