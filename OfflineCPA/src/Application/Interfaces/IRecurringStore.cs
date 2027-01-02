using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Port for repeating entries, their per-period occurrences, and ordered category rules.</summary>
public interface IRecurringStore
{
    Task<IReadOnlyList<RecurringEntry>> ListEntriesAsync(CancellationToken ct = default);
    Task<RecurringEntry?> FindEntryAsync(Guid id, CancellationToken ct = default);
    Task AddEntryAsync(RecurringEntry entry, CancellationToken ct = default);

    Task<IReadOnlyList<RecurringOccurrence>> ListOccurrencesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RecurringOccurrence>> ListOccurrencesForEntryAsync(Guid recurringEntryId, CancellationToken ct = default);
    Task<RecurringOccurrence?> FindOccurrenceAsync(Guid id, CancellationToken ct = default);
    Task<RecurringOccurrence?> FindOccurrenceByPeriodAsync(Guid recurringEntryId, string periodKey, CancellationToken ct = default);
    Task AddOccurrenceAsync(RecurringOccurrence occurrence, CancellationToken ct = default);
    void RemoveOccurrence(RecurringOccurrence occurrence);

    Task<IReadOnlyList<CategoryRule>> ListRulesAsync(CancellationToken ct = default);
    Task<CategoryRule?> FindRuleAsync(Guid id, CancellationToken ct = default);
    Task AddRuleAsync(CategoryRule rule, CancellationToken ct = default);
    void RemoveRule(CategoryRule rule);

    Task SaveChangesAsync(CancellationToken ct = default);
}
