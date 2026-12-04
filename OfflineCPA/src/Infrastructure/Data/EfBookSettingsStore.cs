using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfBookSettingsStore(OfflineCPADbContext db) : IBookSettingsStore
{
    public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default) =>
        db.BookSettings.SingleOrDefaultAsync(cancellationToken);

    public async Task SaveAsync(BookSettings settings, CancellationToken cancellationToken = default)
    {
        var existing = await db.BookSettings.SingleOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            db.BookSettings.Add(settings);
        }
        else
        {
            db.Entry(existing).CurrentValues.SetValues(settings);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
