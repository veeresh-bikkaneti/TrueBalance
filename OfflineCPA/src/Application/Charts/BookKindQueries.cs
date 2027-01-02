using Application.Interfaces;
using Domain.Enums;

namespace Application.Charts;

public static class BookKindQueries
{
    /// <summary>No settings store means business books: the stricter rules apply.</summary>
    public static async Task<bool> IsHouseholdAsync(this IBookSettingsStore? settings, CancellationToken ct = default)
        => settings is not null && (await settings.GetAsync(ct))?.Chart == "household";

    public static async Task<IReadOnlySet<Guid>> AssetAccountIdsAsync(this ILedgerStore ledger, CancellationToken ct = default)
        => (await ledger.GetAccountsAsync(ct)).Where(a => a.Type == AccountType.Asset).Select(a => a.Id).ToHashSet();
}
