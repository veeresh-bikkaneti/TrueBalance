using Domain.Entities;

namespace Application.Interfaces;

/// <summary>Port for the payroll records. Saving is separate so a use case can write one unit of work.</summary>
public interface IPayrollStore
{
    Task AddAsync(PayrollRecord record, CancellationToken ct = default);

    Task<PayrollRecord?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>Every payroll period on file, earliest start first.</summary>
    Task<IReadOnlyList<PayrollRecord>> ListAsync(CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
