using Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfChartAccountCounter(OfflineCPADbContext db) : IChartAccountCounter
{
    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        db.Accounts.CountAsync(cancellationToken);
}
