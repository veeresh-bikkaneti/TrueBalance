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
}
