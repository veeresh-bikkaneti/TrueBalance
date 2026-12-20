using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfMileageLogStore(OfflineCPADbContext db) : IMileageLogStore
{
    public async Task AddAsync(MileageLogEntry entry, CancellationToken cancellationToken = default)
    {
        db.MileageLog.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MileageLogEntry>> ListAsync(CancellationToken cancellationToken = default)
    {
        // SQLite stores decimals as TEXT, so an SQL ORDER BY on the odometer
        // would compare text. The rows are materialized first and ordered in memory.
        var rows = await db.MileageLog.ToListAsync(cancellationToken);
        return rows.OrderBy(e => e.Date).ThenBy(e => e.StartOdometer).ToList();
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entry = await db.MileageLog.FindAsync([id], cancellationToken);
        if (entry is not null)
            db.MileageLog.Remove(entry);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        => db.SaveChangesAsync(cancellationToken);
}
