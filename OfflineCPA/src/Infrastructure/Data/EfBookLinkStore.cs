using Application.Ledger;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfBookLinkStore(OfflineCPADbContext db) : IBookLinkStore
{
    public async Task<IReadOnlyList<BookLink>> ListAsync(CancellationToken ct = default)
        => await db.BookLinks.ToListAsync(ct);

    public async Task AddAsync(BookLink link, CancellationToken ct = default) => await db.BookLinks.AddAsync(link, ct);

    public void Remove(BookLink link) => db.BookLinks.Remove(link);

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        // A change is a remove and a record: the inner call joins the outer transaction.
        if (db.Database.CurrentTransaction is not null) return await work();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }
}
