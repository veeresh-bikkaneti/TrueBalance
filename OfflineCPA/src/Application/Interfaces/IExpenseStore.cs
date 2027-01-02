using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Port for expense records: one row per expense from a paper or typed by hand.</summary>
public interface IExpenseStore
{
    Task AddAsync(ExpenseRecord expense, CancellationToken ct = default);

    /// <summary>Null for a deleted expense too: it is kept for the trail, not for work.</summary>
    Task<ExpenseRecord?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>Every expense except the deleted ones.</summary>
    Task<IReadOnlyList<ExpenseRecord>> ListAsync(CancellationToken ct = default);

    /// <summary>Takes out a record that posted nothing. The caller saves.</summary>
    void Remove(ExpenseRecord expense);

    Task SaveChangesAsync(CancellationToken ct = default);
}
