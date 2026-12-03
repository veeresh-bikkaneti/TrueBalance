using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Papers.Templates;

/// <summary>EF adapter for saved paper templates, replacing the old CSV profiles.</summary>
public sealed class EfPaperTemplateStore(OfflineCPADbContext db) : IPaperTemplateStore
{
    public Task<PaperTemplate?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.PaperTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);

    public Task<PaperTemplate?> FindByFingerprintAsync(string kindId, PaperFormat format, string fingerprint, CancellationToken ct = default) =>
        db.PaperTemplates.FirstOrDefaultAsync(
            t => t.KindId == kindId && t.Format == format && t.LayoutFingerprint == fingerprint, ct);

    public async Task<IReadOnlyList<PaperTemplate>> ListByKindAsync(string kindId, CancellationToken ct = default) =>
        await db.PaperTemplates
            .Where(t => t.KindId == kindId)
            .OrderBy(t => t.Name).ThenBy(t => t.Id)
            .ToListAsync(ct);

    public async Task AddAsync(PaperTemplate template, CancellationToken ct = default) =>
        await db.PaperTemplates.AddAsync(template, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var template = await db.PaperTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (template is not null)
        {
            db.PaperTemplates.Remove(template);
        }
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);
}
