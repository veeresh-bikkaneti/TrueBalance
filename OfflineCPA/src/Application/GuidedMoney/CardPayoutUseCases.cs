using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>A positive bank line on a bank or card account that could be a card payout. <c>EntryId</c> is set once it is posted.</summary>
public sealed record CardPayoutRow(Guid RowId, DateOnly Date, Guid BankAccountId, string BankCode, string Description,
    decimal Amount, string Status, Guid? EntryId);

/// <summary>What the screen shows: the payouts to pick from, the accounts it can pick, and the fee account the chart uses.</summary>
public sealed record CardPayoutOverview(IReadOnlyList<CardPayoutRow> Payouts, IReadOnlyList<FlowAccount> BankAccounts,
    IReadOnlyList<FlowAccount> SalesAccounts, string FeeAccountCode, string FeeAccountName);

/// <summary>The Dr/Cr table, and the parts total (gross plus tax minus fee) that the screen compares with the bank line.</summary>
public sealed record CardPayoutPreview(EntryPreview Entry, decimal Parts);

/// <summary>The one plan Preview and Save both use. Save adds the planned accounts only after the checks pass.</summary>
internal sealed record CardPayoutPlan(MoneyEvent Event, AccountPlan? TaxAccount, AccountPlan? FeeAccount,
    IReadOnlyDictionary<Guid, Account> Accounts);

/// <summary>Read side of the Split a card payout screen. Nothing is written here.</summary>
public sealed class GetCardPayout(ILedgerStore ledger, IImportStore imports, IBookSettingsStore settings, IBookLinkStore links)
{
    public async Task<CardPayoutOverview> GetAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var banks = accounts.Where(a => a.IsActive && a.Kind is (AccountKind.Bank or AccountKind.CreditCard)).ToList();
        var liveSplits = await LiveSplitEntriesAsync(ct);
        var payouts = new List<CardPayoutRow>();
        foreach (var bank in banks)
        {
            foreach (var row in await imports.GetAccountRowsAsync(bank.Id, DateOnly.MinValue, DateOnly.MaxValue, ct))
            {
                if (row.Amount <= 0m || row.Status is not (StagedRowStatus.Pending or StagedRowStatus.Posted)) continue;
                // A row already split by a card payout that is still posted is hidden. A reversed split is not live, so its row is listed again.
                if (row.JournalEntryId is { } splitEntryId && liveSplits.Contains(splitEntryId)) continue;
                payouts.Add(new CardPayoutRow(row.Id, row.Date, bank.Id, bank.Code, row.Description, row.Amount,
                    row.Status == StagedRowStatus.Posted ? "posted" : "pending", row.JournalEntryId));
            }
        }
        var (feeCode, feeName) = CardPayoutLines.FeeAccountFor((await settings.GetAsync(ct))?.Chart);
        return new CardPayoutOverview(payouts.OrderByDescending(p => p.Date).ToList(), banks.Select(ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Type == AccountType.Revenue).Select(ToFlow).ToList(), feeCode, feeName);
    }

    /// <summary>The entries a card payout split posted that are still posted. A reversed split is left out.</summary>
    private async Task<HashSet<Guid>> LiveSplitEntriesAsync(CancellationToken ct)
    {
        var live = new HashSet<Guid>();
        foreach (var link in (await links.ListAsync(ct)).Where(l => l.Source == CardPayoutLines.Source))
        {
            if (await ledger.FindEntryAsync(link.EntryId, ct) is { Status: JournalEntryStatus.Posted }) live.Add(link.EntryId);
        }
        return live;
    }

    private static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);
}

/// <summary>Preview: the same checks and lines as Save, with nothing added or posted.</summary>
public sealed class PreviewCardPayout(ILedgerStore ledger, AccountOnFirstUse accountsOnFirstUse, IBookSettingsStore settings)
{
    public async Task<CardPayoutPreview> PreviewAsync(CardPayoutInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        IReadOnlySet<Guid> willBeAdded = new HashSet<Guid>(new[] { plan.TaxAccount, plan.FeeAccount }
            .OfType<AccountPlan>().Where(p => p.WillBeAdded).Select(p => p.Account.Id));
        return new CardPayoutPreview(EntryPreview.Of(plan.Event, plan.Accounts, willBeAdded),
            input.GrossSales + input.SalesTax - input.ProcessorFee);
    }

    /// <summary>Validates the parts against the bank line, finds the accounts (planned, not added), and builds the event.</summary>
    internal async Task<CardPayoutPlan> PlanAsync(CardPayoutInput input, CancellationToken ct)
    {
        CardPayoutLines.ValidateFields(input);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = accounts.FirstOrDefault(a => a.Id == input.BankAccountId && a.IsActive
                && a.Kind is (AccountKind.Bank or AccountKind.CreditCard))
            ?? throw new LedgerRuleException("Pick the bank or card account the payout landed in.");
        var sales = accounts.FirstOrDefault(a => a.Id == input.SalesAccountId && a.IsActive && a.Type == AccountType.Revenue)
            ?? throw new LedgerRuleException("Pick an active income account for the card sales.");
        var (feeCode, feeName) = CardPayoutLines.FeeAccountFor((await settings.GetAsync(ct))?.Chart);

        var tax = input.SalesTax > 0m
            ? await accountsOnFirstUse.PlanAsync(CardPayoutLines.TaxCode, CardPayoutLines.TaxName, AccountType.Liability, ct)
            : null;
        var fee = input.ProcessorFee > 0m
            ? await accountsOnFirstUse.PlanAsync(feeCode, feeName, AccountType.Expense, ct)
            : null;

        var shown = new Dictionary<Guid, Account> { [bank.Id] = bank, [sales.Id] = sales };
        if (tax is not null) shown[tax.Account.Id] = tax.Account;
        if (fee is not null) shown[fee.Account.Id] = fee.Account;
        var built = CardPayoutLines.Build(input, Guid.NewGuid(), sales.Id, tax?.Account.Id, fee?.Account.Id);
        return new CardPayoutPlan(built, tax, fee, shown);
    }
}

/// <summary>
/// BG-379 save: one transaction. The lock is checked first, then any missing account is added, then the money is posted
/// through <see cref="MoneyEventPosting"/>. A refusal leaves no account, entry, link or bank-line change.
/// </summary>
public sealed class RecordCardPayout(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewCardPayout preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(CardPayoutInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        if (plan.TaxAccount is { } tax) await accountsOnFirstUse.EnsureAsync(tax, ct);
        if (plan.FeeAccount is { } fee) await accountsOnFirstUse.EnsureAsync(fee, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}
