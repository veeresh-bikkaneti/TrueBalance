using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

/// <param name="Choices">Only kinds that fit the account's own type.</param>
public sealed record AccountKindView(
    Guid AccountId, string Code, string Name, AccountType Type, AccountKind Kind, IReadOnlyList<AccountKind> Choices);

/// <summary>
/// The accounts whose kind a person may set: the ones they added, plus any old built-in account
/// that never got a kind. Built-in accounts keep theirs, because pickers and reports lean on them.
/// An expense account can only be marked as meals, and only when the person added it.
/// </summary>
public sealed class ListAccountKinds(IChartStore chart, IChartOfAccountsSeeder seeder, IBookSettingsStore settings, IPiiMasker masker)
{
    // Starting balances is left out on purpose: only the built-in equity account holds them.
    public static IReadOnlyList<AccountKind> For(AccountType type) => type switch
    {
        AccountType.Asset => [AccountKind.Bank, AccountKind.Receivable, AccountKind.Inventory, AccountKind.FixedAsset,
            AccountKind.AccumulatedDepreciation, AccountKind.NotSure],
        AccountType.Liability => [AccountKind.CreditCard, AccountKind.Payable, AccountKind.PayrollLiability, AccountKind.SalesTaxPayable,
            AccountKind.Loan, AccountKind.NotSure],
        AccountType.Equity => [AccountKind.OwnerDraws, AccountKind.OwnerContributions, AccountKind.NotSure],
        AccountType.Expense => [AccountKind.Meals, AccountKind.NotSure],
        _ => []
    };

    public async Task<IReadOnlyList<AccountKindView>> HandleAsync(CancellationToken ct = default)
    {
        var book = await settings.GetAsync(ct);
        var seeded = book is null ? [] : (await seeder.LoadAsync(book.Chart, ct)).Accounts;
        var builtIn = seeded.Select(a => a.Code).ToHashSet();
        // By name for expenses: a built-in one can sit on a moved code, and a person's own can hold a seeded code.
        var builtInExpense = seeded.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (await chart.ListAsync(ct))
            .Where(a => a.IsActive && For(a.Type).Count > 0
                && (a.Type == AccountType.Expense
                    ? !builtInExpense.Contains(a.Name)
                    : !builtIn.Contains(a.Code) || a.Kind is null or AccountKind.NotSure))
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => new AccountKindView(a.Id, a.Code, masker.Mask(a.Name), a.Type, a.Kind ?? AccountKind.NotSure, For(a.Type)))
            .ToList();
    }
}

public sealed class SetAccountKind(ListAccountKinds kinds, IChartStore chart, ILedgerStore ledger, IClock clock)
{
    public async Task HandleAsync(Guid accountId, string? kindName, CancellationToken ct = default)
    {
        var account = (await kinds.HandleAsync(ct)).FirstOrDefault(a => a.AccountId == accountId)
            ?? throw new LedgerRuleException("You can only set the kind of an account you added.");
        var name = (kindName ?? string.Empty).Trim();
        if (name.Length == 0 || name.Any(char.IsAsciiDigit) || !Enum.TryParse<AccountKind>(name, ignoreCase: true, out var kind)
            || !account.Choices.Contains(kind))
            throw new LedgerRuleException($"That kind does not fit {account.Code}. Pick one from the list.");
        await chart.SetKindAsync(accountId, kind, ct);
        await ledger.AppendAuditAsync(LedgerAuditRecord.For(LedgerAction.AccountKindSet, LedgerAction.AccountKindSet.ToEventName(),
            "local", clock.UtcNow, null, null, $"account {account.Code} kind changed from {account.Kind} to {kind}"), ct);
        await ledger.SaveChangesAsync(ct);
    }
}
