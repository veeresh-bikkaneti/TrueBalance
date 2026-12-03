using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Port for expense records: one row per expense from a paper or typed by hand.</summary>
public interface IExpenseStore
{
    Task AddAsync(ExpenseRecord expense, CancellationToken ct = default);

    Task<ExpenseRecord?> FindAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ExpenseRecord>> ListAsync(CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
