using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Domain.Ledger;

namespace Application.Ledger;

/// <summary>An account a flow needs. <c>WillBeAdded</c> is true when it is not in the chart yet and the save will add it.</summary>
public sealed record AccountPlan(Account Account, bool WillBeAdded);

/// <summary>
/// Finds or adds one account a flow needs on first use. Codes and names are unique in the chart, so this never changes a
/// user's own account: it reuses an active account only when name and type match, plans a new one only when the code is
/// free, and otherwise refuses. Preview calls <see cref="Plan"/> and saves nothing; Save calls <see cref="EnsureAsync"/>.
/// </summary>
public sealed class AccountOnFirstUse(IChartStore chart)
{
    public static AccountPlan Plan(IReadOnlyList<Account> accounts, string code, string name, AccountType type)
    {
        if (accounts.FirstOrDefault(a => a.Code == code) is { } held)
        {
            if (held.IsActive && SameName(held.Name, name) && held.Type == type) return new AccountPlan(held, false);
            throw new LedgerRuleException(
                $"Code {code} is already used by {held.Name}. Nothing was posted. Change that account, or use another code.");
        }
        if (accounts.FirstOrDefault(a => SameName(a.Name, name)) is { } named)
        {
            if (named.IsActive && named.Type == type) return new AccountPlan(named, false);
            throw new LedgerRuleException(
                $"An account named {named.Name} is already in the chart at {named.Code}, but it is inactive or a different type. Nothing was posted.");
        }
        return new AccountPlan(new Account { Code = code, Name = name, Type = type }, true);
    }

    public async Task<AccountPlan> PlanAsync(string code, string name, AccountType type, CancellationToken ct = default)
        => Plan(await chart.ListAsync(ct), code, name, type);

    /// <summary>Adds the planned account when it is missing. Call this only after the period lock has been checked.</summary>
    public async Task<Account> EnsureAsync(AccountPlan plan, CancellationToken ct = default)
    {
        if (plan.WillBeAdded) await chart.AddAsync(plan.Account, ct);
        return plan.Account;
    }

    public async Task<Account> EnsureAsync(string code, string name, AccountType type, CancellationToken ct = default)
        => await EnsureAsync(await PlanAsync(code, name, type, ct), ct);

    private static bool SameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
