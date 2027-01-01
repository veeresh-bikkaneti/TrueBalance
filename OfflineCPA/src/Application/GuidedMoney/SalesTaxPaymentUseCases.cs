using System.Globalization;
using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

public sealed record FlowAccount(Guid AccountId, string Code, string Name);

/// <summary>What the screen shows before a payment: what is owed on 2260, the last payment, and the accounts it can pick.</summary>
public sealed record SalesTaxOverview(decimal Owed, DateOnly? LastPaid, IReadOnlyList<FlowAccount> BankAccounts,
    IReadOnlyList<FlowAccount> ExpenseAccounts);

/// <summary><c>Limit</c> is the most tax this save can pay: what is owed, plus any tax already held by the entry chosen.</summary>
public sealed record SalesTaxPreview(EntryPreview Entry, decimal Owed, decimal Limit);

/// <summary>The one plan Preview and Save both use. Save adds the planned account only after the checks pass.</summary>
internal sealed record SalesTaxPlan(MoneyEvent Event, AccountPlan TaxAccount, IReadOnlyDictionary<Guid, Account> Accounts,
    decimal Owed, decimal Limit);

/// <summary>Read side of the Pay sales tax screen. Nothing is written here.</summary>
public sealed class GetSalesTaxPayment(ILedgerStore ledger, IBookLinkStore links)
{
    public async Task<SalesTaxOverview> GetAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var tax = accounts.FirstOrDefault(a => a.Code == SalesTaxPaymentLines.Code && a.Type == AccountType.Liability);
        var owed = tax is null ? 0m : OwedOn(await ledger.GetAccountBalancesAsync(ct), tax.Id);
        return new SalesTaxOverview(owed, await LastPaidAsync(ct),
            accounts.Where(a => a.IsActive && a.Kind is (AccountKind.Bank or AccountKind.CreditCard)).Select(ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Expense).Select(ToFlow).ToList());
    }

    /// <summary>The credit balance of 2260, which is what the business owes the state. A debit balance owes nothing.</summary>
    internal static decimal OwedOn(IReadOnlyList<AccountBalance> balances, Guid accountId)
        => Math.Max(0m, -(balances.FirstOrDefault(b => b.AccountId == accountId)?.Balance ?? 0m));

    private async Task<DateOnly?> LastPaidAsync(CancellationToken ct)
    {
        DateOnly? last = null;
        foreach (var link in (await links.ListAsync(ct)).Where(l => l.Source == SalesTaxPaymentLines.Source && l.Role == LinkRole.Origin))
        {
            var entry = await ledger.FindEntryAsync(link.EntryId, ct);
            if (entry is { Status: JournalEntryStatus.Posted } && (last is null || entry.Date > last)) last = entry.Date;
        }
        return last;
    }

    private static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);
}

/// <summary>Preview: the same checks and lines as Save, with nothing added or posted.</summary>
public sealed class PreviewSalesTaxPayment(ILedgerStore ledger, AccountOnFirstUse accountsOnFirstUse)
{
    public async Task<SalesTaxPreview> PreviewAsync(SalesTaxPaymentInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        IReadOnlySet<Guid> willBeAdded = plan.TaxAccount.WillBeAdded
            ? new HashSet<Guid> { plan.TaxAccount.Account.Id }
            : new HashSet<Guid>();
        return new SalesTaxPreview(EntryPreview.Of(plan.Event, plan.Accounts, willBeAdded), plan.Owed, plan.Limit);
    }

    /// <summary>Validates the input, finds the accounts (planned, not added), and builds the event. Refuses with the screen's sentence.</summary>
    internal async Task<SalesTaxPlan> PlanAsync(SalesTaxPaymentInput input, CancellationToken ct)
    {
        SalesTaxPaymentLines.ValidateFields(input);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = accounts.FirstOrDefault(a => a.Id == input.PaidFromAccountId && a.IsActive
                && a.Kind is (AccountKind.Bank or AccountKind.CreditCard))
            ?? throw new LedgerRuleException("Pick the bank or card account it was paid from.");
        var tax = await accountsOnFirstUse.PlanAsync(SalesTaxPaymentLines.Code, SalesTaxPaymentLines.Name, AccountType.Liability, ct);
        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank, [tax.Account.Id] = tax.Account };

        Guid? feeId = null;
        if (input.LateFee > 0m)
        {
            var fee = accounts.FirstOrDefault(a => a.Id == input.FeeAccountId && a.IsActive && a.Type == AccountType.Expense)
                ?? throw new LedgerRuleException("Pick an active expense account for the late fee.");
            shown[fee.Id] = fee;
            feeId = fee.Id;
        }

        var owed = tax.WillBeAdded ? 0m
            : GetSalesTaxPayment.OwedOn(await ledger.GetAccountBalancesAsync(ct), tax.Account.Id);
        var limit = owed;
        if (input.Entry?.EntryId is { } chosen && await ledger.FindEntryAsync(chosen, ct) is { } entry)
            limit += Math.Max(0m, entry.Postings.Where(p => p.AccountId == tax.Account.Id).Sum(p => p.Amount));
        if (input.Amount > limit)
            throw new LedgerRuleException(
                $"This is more than the {Usd(limit)} you owe. Enter the tax part only, and put any late fee below.");

        var built = SalesTaxPaymentLines.Build(input, Guid.NewGuid(), tax.Account.Id, bank.Id, feeId);
        return new SalesTaxPlan(built, tax, shown, owed, limit);
    }

    internal static string Usd(decimal amount) => "$" + amount.ToString("N2", CultureInfo.InvariantCulture);
}

/// <summary>
/// BG-377 save: one transaction. The lock is checked first, then the account is added if it is missing, then the money is
/// posted through <see cref="MoneyEventPosting"/>. A refusal leaves no account, entry, link or bank-line change.
/// </summary>
public sealed class RecordSalesTaxPayment(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewSalesTaxPayment preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(SalesTaxPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.DatePaid, ct);
        await accountsOnFirstUse.EnsureAsync(plan.TaxAccount, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}

/// <summary>Bank lines and entries that could be this payment: the same matching rule the other flows use.</summary>
public sealed class ListSalesTaxMatches(BookLinking linking, ILedgerStore ledger, IImportStore imports)
{
    public async Task<IReadOnlyList<LinkCandidate>> ListAsync(Guid accountId, decimal signedAmount, DateOnly date,
        CancellationToken ct = default)
    {
        var entries = (await linking.Candidates(accountId, signedAmount, date, LinkRole.Origin, ct)).ToDictionary(c => c.EntryId);
        var names = (await ledger.GetAccountsAsync(ct)).ToDictionary(a => a.Id, a => a.Name);
        var found = new List<LinkCandidate>();
        foreach (var id in await linking.PossibleMatchesAsync(accountId, signedAmount, date, ct))
        {
            if (await imports.FindRowAsync(id, ct) is { } row)
                found.Add(new LinkCandidate(id, row.Date, names.GetValueOrDefault(row.BankAccountId, string.Empty), row.Amount, row.Description));
            else if (entries.TryGetValue(id, out var entry))
                found.Add(entry);
        }
        return found;
    }
}
