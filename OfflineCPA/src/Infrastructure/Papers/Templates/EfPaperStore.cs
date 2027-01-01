using Application.Papers.Ports;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Papers.Templates;

/// <summary>EF adapter for the paper inbox records: one row per dropped file.</summary>
public sealed class EfPaperStore(OfflineCPADbContext db) : IPaperStore
{
    public async Task AddAsync(PaperRecord paper, CancellationToken ct = default) =>
        await db.PaperRecords.AddAsync(paper, ct);

    public Task<PaperRecord?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.PaperRecords.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<PaperRecord>> ListAsync(CancellationToken ct = default) =>
        await db.PaperRecords
            .OrderByDescending(p => p.CreatedUtc).ThenByDescending(p => p.Id)
            .ToListAsync(ct);

    public async Task RemoveAsync(Guid id, CancellationToken ct = default)
    {
        var paper = await db.PaperRecords.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (paper is not null) db.PaperRecords.Remove(paper);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
