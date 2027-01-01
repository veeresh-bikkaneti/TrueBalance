using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>What the Record card interest screen sends. <c>StatementDate</c> is the date the charge shows on the statement.</summary>
public sealed record CardInterestInput(DateOnly StatementDate, decimal Amount, Guid CardAccountId, EntryChoice? Entry);

/// <summary>The credit card accounts it can charge, and the interest account the charge posts to.</summary>
public sealed record CardInterestOverview(IReadOnlyList<FlowAccount> CardAccounts, string InterestAccountCode, string InterestAccountName);

/// <summary>The Dr/Cr table for the screen.</summary>
public sealed record CardInterestPreview(EntryPreview Entry);

/// <summary>The event, the accounts it may add, and the accounts it shows. Preview and Save both build it.</summary>
internal sealed record CardInterestPlan(MoneyEvent Event, IReadOnlyList<AccountPlan> Planned, IReadOnlyDictionary<Guid, Account> Accounts);

/// <summary>BG-380: card interest is its own charge. Dr interest expense, Cr card.</summary>
public static class CardInterestLines
{
    public const string Source = "card-interest";

    public static void ValidateFields(CardInterestInput input)
    {
        if (input.Amount <= 0m) throw new LedgerRuleException("Enter the interest, like 12.34.");
        Money.Validated(input.Amount);
    }
}

/// <summary>Read side of the Record card interest screen. Nothing is written here.</summary>
public sealed class GetCardInterest(ILedgerStore ledger, IBookSettingsStore settings)
{
    public async Task<CardInterestOverview> GetAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        var (code, name) = InterestLines.For((await settings.GetAsync(ct))?.Chart);
        return new CardInterestOverview(
            accounts.Where(a => a.IsActive && a.Kind == AccountKind.CreditCard).Select(a => new FlowAccount(a.Id, a.Code, a.Name)).ToList(),
            code, name);
    }
}

/// <summary>Preview: the same checks and lines as Save, with nothing added or posted.</summary>
public sealed class PreviewCardInterest(ILedgerStore ledger, IBookSettingsStore settings)
{
    public async Task<CardInterestPreview> PreviewAsync(CardInterestInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        IReadOnlySet<Guid> willBeAdded = new HashSet<Guid>(plan.Planned.Where(p => p.WillBeAdded).Select(p => p.Account.Id));
        return new CardInterestPreview(EntryPreview.Of(plan.Event, plan.Accounts, willBeAdded));
    }

    internal async Task<CardInterestPlan> PlanAsync(CardInterestInput input, CancellationToken ct)
    {
        CardInterestLines.ValidateFields(input);
        var accounts = await ledger.GetAccountsAsync(ct);
        var card = accounts.FirstOrDefault(a => a.Id == input.CardAccountId && a.IsActive && a.Kind == AccountKind.CreditCard)
            ?? throw new LedgerRuleException("Pick the card the interest was charged to.");
        await RefuseIfChargedAsync(card.Id, input.StatementDate, accounts, ct);

        var (code, name) = InterestLines.For((await settings.GetAsync(ct))?.Chart);
        var interest = AccountOnFirstUse.Plan(accounts, code, name, AccountType.Expense);
        var built = new MoneyEvent(CardInterestLines.Source, Guid.NewGuid(), input.StatementDate, card.Id, -input.Amount,
            new List<EventLine> { new(interest.Account.Id, input.Amount, "Card interest") }, "Card interest",
            input.Entry ?? new EntryChoice("new"), "charge", interest.Account.Id);
        return new CardInterestPlan(built, new List<AccountPlan> { interest },
            new Dictionary<Guid, Account> { [card.Id] = card, [interest.Account.Id] = interest.Account });
    }

    /// <summary>
    /// Checks the books, not the links. A posted entry dated on the statement date that credits this card and debits an
    /// interest expense account is a charge already in the books. A reversed entry has status Reversed, so it does not block.
    /// </summary>
    private async Task RefuseIfChargedAsync(Guid cardId, DateOnly statementDate, IReadOnlyList<Account> accounts, CancellationToken ct)
    {
        var interestIds = accounts
            .Where(a => a.Type == AccountType.Expense && a.Name.Contains("interest", StringComparison.OrdinalIgnoreCase))
            .Select(a => a.Id).ToHashSet();
        var lines = await ledger.GetLedgerLinesAsync(statementDate, statementDate, ct);
        var charged = lines.Where(l => l.Status == JournalEntryStatus.Posted).GroupBy(l => l.EntryId)
            .Any(entry => entry.Any(l => l.AccountId == cardId && l.Amount < 0m)
                && entry.Any(l => interestIds.Contains(l.AccountId) && l.Amount > 0m));
        if (charged)
            throw new LedgerRuleException("This card already has an interest charge for that statement date. Nothing was posted.");
    }
}

/// <summary>BG-380 save: one transaction, the lock and the duplicate check first, then the charge posted through <see cref="MoneyEventPosting"/>.</summary>
public sealed class RecordCardInterest(ILedgerStore ledger, IBookLinkStore links, AccountOnFirstUse accountsOnFirstUse,
    PreviewCardInterest preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(CardInterestInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.StatementDate, ct);
        foreach (var planned in plan.Planned) await accountsOnFirstUse.EnsureAsync(planned, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}
