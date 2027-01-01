using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Shareholder names for S corporation tax payments (TD-038).</summary>
public interface IShareholderStore
{
    Task<IReadOnlyList<Shareholder>> ListAsync(CancellationToken ct = default);
    Task<Shareholder?> FindAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Shareholder shareholder, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
