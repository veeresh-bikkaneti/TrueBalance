using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfImportStore(OfflineCPADbContext db) : IImportStore
{
    public async Task AddBatchAsync(ImportBatch batch, CancellationToken ct = default)
        => await db.ImportBatches.AddAsync(batch, ct);

    public Task<ImportBatch?> FindBatchAsync(Guid id, CancellationToken ct = default)
        => db.ImportBatches.FirstOrDefaultAsync(b => b.Id == id, ct);

    public async Task<IReadOnlyList<ImportBatch>> GetBatchesAsync(CancellationToken ct = default)
        => await db.ImportBatches.OrderByDescending(b => b.CreatedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, int>> WaitingCountsAsync(CancellationToken ct = default)
        => await db.StagedRows.Where(r => r.Status == StagedRowStatus.Pending || r.Status == StagedRowStatus.Duplicate)
            .GroupBy(r => r.BatchId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);

    public Task AddRowsAsync(IEnumerable<StagedRow> rows, CancellationToken ct = default)
        => db.StagedRows.AddRangeAsync(rows, ct);

    public Task<StagedRow?> FindRowAsync(Guid id, CancellationToken ct = default)
        => db.StagedRows.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<StagedRow>> GetRowsAsync(Guid batchId, CancellationToken ct = default,
        bool includeDiscarded = false)
        => await db.StagedRows
            .Where(r => r.BatchId == batchId && (includeDiscarded || r.Status != StagedRowStatus.Discarded))
            .OrderBy(r => r.RowNumber)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<StagedRow>> GetAccountRowsAsync(
        Guid bankAccountId, DateOnly from, DateOnly to, CancellationToken ct = default)
        => await db.StagedRows
            .Where(r => r.BankAccountId == bankAccountId && r.Date >= from && r.Date <= to
                && r.Status != StagedRowStatus.Discarded)
            .ToListAsync(ct);

    public Task<Guid?> LastPostedCategoryAsync(string matchKey, CancellationToken ct = default)
        => db.StagedRows
            .Where(r => r.MatchKey == matchKey && r.Status == StagedRowStatus.Posted)
            .OrderByDescending(r => r.PostedAtUtc)
            .Select(r => r.CategoryAccountId)
            .FirstOrDefaultAsync(ct);

    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken ct = default)
        => db.Accounts.AnyAsync(a => a.Id == accountId, ct);

    public Task<AccountType?> FindAccountTypeAsync(Guid accountId, CancellationToken ct = default)
        => db.Accounts.Where(a => a.Id == accountId).Select(a => (AccountType?)a.Type).FirstOrDefaultAsync(ct);

    // The old CsvMappingProfiles table is gone: profiles live in PaperTemplates
    // (kind "statement"). Profiles handed out are remembered so a later save
    // writes their changes back into the template row.
    private readonly Dictionary<CsvMappingProfile, PaperTemplate> _profiles = new();

    public async Task<CsvMappingProfile?> FindProfileAsync(string bankName, PaperFormat format = PaperFormat.Csv, CancellationToken ct = default)
    {
        var template = await db.PaperTemplates
            .FirstOrDefaultAsync(t => t.KindId == CsvProfileTemplates.StatementKindId && t.Name == bankName
                && t.Format == format, ct);
        if (template is null)
        {
            return null;
        }

        var profile = CsvProfileTemplates.ToProfile(template);
        _profiles[profile] = template;
        return profile;
    }

    public async Task AddProfileAsync(CsvMappingProfile profile, CancellationToken ct = default)
    {
        var template = new PaperTemplate
        {
            Name = profile.BankName,
            KindId = CsvProfileTemplates.StatementKindId,
            Format = profile.Format
        };
        await db.PaperTemplates.AddAsync(template, ct);
        _profiles[profile] = template;
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        foreach (var (profile, template) in _profiles)
        {
            CsvProfileTemplates.ApplyToTemplate(profile, template);
        }

        await db.SaveChangesAsync(ct);
    }
}
