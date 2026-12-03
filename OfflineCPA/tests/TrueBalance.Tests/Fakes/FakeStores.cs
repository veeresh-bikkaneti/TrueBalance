using Application.Interfaces;
using Domain.Entities;

namespace TrueBalance.Tests.Fakes;

public sealed class FakeMileageLogStore : IMileageLogStore
{
    public List<MileageLogEntry> Entries { get; } = new();

    public Task AddAsync(MileageLogEntry entry, CancellationToken cancellationToken = default)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MileageLogEntry>> ListAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<MileageLogEntry>>(Entries.OrderBy(e => e.Date).ToList());
}

public sealed class FakeExpenseStore : IExpenseStore
{
    public List<ExpenseRecord> Records { get; } = new();

    public Task AddAsync(ExpenseRecord expense, CancellationToken ct = default)
    {
        Records.Add(expense);
        return Task.CompletedTask;
    }

    public Task<ExpenseRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Records.FirstOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<ExpenseRecord>> ListAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<ExpenseRecord>>(Records.OrderBy(e => e.Date).ToList());

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}
