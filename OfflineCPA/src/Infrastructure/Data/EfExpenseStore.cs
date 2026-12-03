using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfExpenseStore(OfflineCPADbContext db) : IExpenseStore
{
    public async Task AddAsync(ExpenseRecord expense, CancellationToken ct = default)
    {
        await db.Expenses.AddAsync(expense, ct);
        await db.SaveChangesAsync(ct);
    }

    public Task<ExpenseRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => db.Expenses.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<ExpenseRecord>> ListAsync(CancellationToken ct = default)
    {
        // SQLite stores decimals as TEXT, so ordering happens in memory, not in SQL.
        var rows = await db.Expenses.ToListAsync(ct);
        return rows.OrderBy(e => e.Date).ThenBy(e => e.CreatedUtc).ToList();
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
