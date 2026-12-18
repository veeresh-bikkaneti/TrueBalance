using Application.Interfaces;
using Domain.Enums;

namespace Application.Ledger;

/// <summary>One chart of accounts row for pickers: id, code, name, type and active flag.</summary>
public sealed record ChartAccountDto(Guid AccountId, string Code, string Name, AccountType Type, bool IsActive);

/// <summary>Lists the whole chart of accounts (active and inactive) for the screens' pickers.</summary>
public sealed class GetChartAccounts(ILedgerStore store)
{
    public async Task<IReadOnlyList<ChartAccountDto>> HandleAsync(CancellationToken ct = default)
    {
        var accounts = await store.GetAccountsAsync(ct);
        return accounts
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => new ChartAccountDto(a.Id, a.Code, a.Name, a.Type, a.IsActive))
            .ToList();
    }
}
