using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Adds to the chart of accounts. Kept apart from the ledger store so posting never grows a write path for accounts.</summary>
public interface IChartStore
{
    Task<IReadOnlyList<Account>> ListAsync(CancellationToken ct = default);
    Task AddAsync(Account account, CancellationToken ct = default);
    Task SetKindAsync(Guid accountId, Domain.Enums.AccountKind kind, CancellationToken ct = default);
}
