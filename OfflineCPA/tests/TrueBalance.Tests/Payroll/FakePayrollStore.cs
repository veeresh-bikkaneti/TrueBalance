using Application.Interfaces;
using Domain.Entities;

namespace TrueBalance.Tests.Payroll;

/// <summary>Plain-list IPayrollStore for use case tests. No rules live here.</summary>
public sealed class FakePayrollStore : IPayrollStore
{
    public List<PayrollRecord> Records { get; } = new();

    public Task AddAsync(PayrollRecord record, CancellationToken ct = default)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }

    public Task<PayrollRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Records.FirstOrDefault(r => r.Id == id));

    public Task<IReadOnlyList<PayrollRecord>> ListAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<PayrollRecord>>(Records.OrderBy(r => r.PeriodStart).ToList());

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}
