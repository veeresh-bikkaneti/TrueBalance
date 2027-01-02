using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

/// <summary>EF Core store for shareholder names (TD-038).</summary>
public sealed class EfShareholderStore(OfflineCPADbContext db) : IShareholderStore
{
    public async Task<IReadOnlyList<Shareholder>> ListAsync(CancellationToken ct = default)
        => await db.Shareholders.OrderBy(s => s.CreatedUtc).ThenBy(s => s.Id).ToListAsync(ct);

    public Task<Shareholder?> FindAsync(Guid id, CancellationToken ct = default)
        => db.Shareholders.FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task AddAsync(Shareholder shareholder, CancellationToken ct = default)
        => await db.Shareholders.AddAsync(shareholder, ct);

    public Task SaveChangesAsync(CancellationToken ct = default)
        => db.SaveChangesAsync(ct);
}
