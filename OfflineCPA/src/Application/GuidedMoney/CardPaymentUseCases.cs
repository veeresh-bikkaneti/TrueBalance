using Application.Interfaces;
using Application.Ledger;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.GuidedMoney;

/// <summary>What the Pay a card screen sends. <c>Amount</c> is the whole payment; it is never split.</summary>
public sealed record CardPaymentInput(DateOnly Date, decimal Amount, Guid CardAccountId, Guid BankAccountId, EntryChoice? Entry);

/// <summary>The bank accounts it can pay from, and the credit card accounts it can pay to.</summary>
public sealed record CardPaymentOverview(IReadOnlyList<FlowAccount> BankAccounts, IReadOnlyList<FlowAccount> CardAccounts);

/// <summary>The Dr/Cr table for the screen.</summary>
public sealed record CardPaymentPreview(EntryPreview Entry);

/// <summary>The event and the accounts it shows. Preview and Save both build it.</summary>
internal sealed record CardPaymentPlan(MoneyEvent Event, IReadOnlyDictionary<Guid, Account> Accounts);

/// <summary>BG-380: a card payment is never split. Dr card, Cr bank, the whole amount.</summary>
public static class CardPaymentLines
{
    public const string Source = "card-payment";

    public static void ValidateFields(CardPaymentInput input)
    {
        if (input.Amount <= 0m) throw new LedgerRuleException("Enter the payment, like 250.00.");
        Money.Validated(input.Amount);
    }

    public static MoneyEvent Build(CardPaymentInput input, Guid sourceId) => new(Source, sourceId, input.Date, input.BankAccountId,
        -input.Amount, new List<EventLine> { new(input.CardAccountId, input.Amount, "Card payment") }, "Card payment",
        input.Entry ?? new EntryChoice("new"), "payment", input.CardAccountId);
}

/// <summary>Read side of the Pay a card screen. Nothing is written here.</summary>
public sealed class GetCardPayment(ILedgerStore ledger)
{
    public async Task<CardPaymentOverview> GetAsync(CancellationToken ct = default)
    {
        var accounts = await ledger.GetAccountsAsync(ct);
        return new CardPaymentOverview(
            accounts.Where(a => a.IsActive && a.Kind == AccountKind.Bank).Select(ToFlow).ToList(),
            accounts.Where(a => a.IsActive && a.Kind == AccountKind.CreditCard).Select(ToFlow).ToList());
    }

    private static FlowAccount ToFlow(Account a) => new(a.Id, a.Code, a.Name);
}

/// <summary>Preview: the same checks and lines as Save, with nothing added or posted.</summary>
public sealed class PreviewCardPayment(ILedgerStore ledger)
{
    public async Task<CardPaymentPreview> PreviewAsync(CardPaymentInput input, CancellationToken ct = default)
    {
        var plan = await PlanAsync(input, ct);
        return new CardPaymentPreview(EntryPreview.Of(plan.Event, plan.Accounts, new HashSet<Guid>()));
    }

    internal async Task<CardPaymentPlan> PlanAsync(CardPaymentInput input, CancellationToken ct)
    {
        CardPaymentLines.ValidateFields(input);
        var accounts = await ledger.GetAccountsAsync(ct);
        var bank = accounts.FirstOrDefault(a => a.Id == input.BankAccountId && a.IsActive && a.Kind == AccountKind.Bank)
            ?? throw new LedgerRuleException("Pick the bank account the payment left from.");
        var card = accounts.FirstOrDefault(a => a.Id == input.CardAccountId && a.IsActive && a.Kind == AccountKind.CreditCard)
            ?? throw new LedgerRuleException("Pick the card account this payment pays.");
        return new CardPaymentPlan(CardPaymentLines.Build(input, Guid.NewGuid()),
            new Dictionary<Guid, Account> { [bank.Id] = bank, [card.Id] = card });
    }
}

/// <summary>BG-380 save: one transaction, the lock checked first, then the money posted through <see cref="MoneyEventPosting"/>.</summary>
public sealed class RecordCardPayment(ILedgerStore ledger, IBookLinkStore links, PreviewCardPayment preview, MoneyEventPosting posting)
{
    public Task<Guid> HandleAsync(CardPaymentInput input, CancellationToken ct = default) => links.InTransactionAsync(async () =>
    {
        if (input.Entry is null)
            throw new LedgerRuleException("Say how to record this: post a new entry, or use the bank line already imported.");
        var plan = await preview.PlanAsync(input, ct);
        await ledger.EnsureOpenForDateAsync(input.Date, ct);
        return await posting.RecordAsync(plan.Event, ct);
    }, ct);
}
