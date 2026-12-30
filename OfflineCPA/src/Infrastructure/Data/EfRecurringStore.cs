using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

/// <summary>EF Core store for recurring entries, per-period occurrences, and ordered category rules.</summary>
public sealed class EfRecurringStore(OfflineCPADbContext db) : IRecurringStore
{
    public async Task<IReadOnlyList<RecurringEntry>> ListEntriesAsync(CancellationToken ct = default)
        => await db.RecurringEntries.OrderBy(e => e.CreatedUtc).ThenBy(e => e.Id).ToListAsync(ct);

    public Task<RecurringEntry?> FindEntryAsync(Guid id, CancellationToken ct = default)
        => db.RecurringEntries.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task AddEntryAsync(RecurringEntry entry, CancellationToken ct = default)
        => await db.RecurringEntries.AddAsync(entry, ct);

    public async Task<IReadOnlyList<RecurringOccurrence>> ListOccurrencesAsync(CancellationToken ct = default)
        => await db.RecurringOccurrences.OrderBy(o => o.DueDate).ThenBy(o => o.CreatedUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<RecurringOccurrence>> ListOccurrencesForEntryAsync(Guid recurringEntryId, CancellationToken ct = default)
        => await db.RecurringOccurrences.Where(o => o.RecurringEntryId == recurringEntryId)
            .OrderBy(o => o.DueDate).ThenBy(o => o.CreatedUtc).ToListAsync(ct);

    public Task<RecurringOccurrence?> FindOccurrenceAsync(Guid id, CancellationToken ct = default)
        => db.RecurringOccurrences.FirstOrDefaultAsync(o => o.Id == id, ct);

    public Task<RecurringOccurrence?> FindOccurrenceByPeriodAsync(Guid recurringEntryId, string periodKey, CancellationToken ct = default)
        => db.RecurringOccurrences.FirstOrDefaultAsync(o => o.RecurringEntryId == recurringEntryId && o.PeriodKey == periodKey, ct);

    public async Task AddOccurrenceAsync(RecurringOccurrence occurrence, CancellationToken ct = default)
        => await db.RecurringOccurrences.AddAsync(occurrence, ct);

    public void RemoveOccurrence(RecurringOccurrence occurrence)
        => db.RecurringOccurrences.Remove(occurrence);

    public async Task<IReadOnlyList<CategoryRule>> ListRulesAsync(CancellationToken ct = default)
        => await db.CategoryRules
            .OrderBy(r => r.Learned)
            .ThenBy(r => r.SortOrder)
            .ThenBy(r => r.CreatedUtc)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);

    public Task<CategoryRule?> FindRuleAsync(Guid id, CancellationToken ct = default)
        => db.CategoryRules.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task AddRuleAsync(CategoryRule rule, CancellationToken ct = default)
        => await db.CategoryRules.AddAsync(rule, ct);

    public void RemoveRule(CategoryRule rule)
        => db.CategoryRules.Remove(rule);

    public Task SaveChangesAsync(CancellationToken ct = default)
        => db.SaveChangesAsync(ct);
}
