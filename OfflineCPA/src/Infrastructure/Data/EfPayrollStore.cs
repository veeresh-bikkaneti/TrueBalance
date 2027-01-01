using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class EfPayrollStore(OfflineCPADbContext db) : IPayrollStore, IPayrollTaxPaymentStore
{
    public async Task AddAsync(PayrollRecord record, CancellationToken ct = default)
    {
        await db.PayrollRecords.AddAsync(record, ct);
        await db.SaveChangesAsync(ct);
    }

    public Task<PayrollRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => db.PayrollRecords.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<PayrollRecord>> ListAsync(CancellationToken ct = default)
    {
        // SQLite stores decimals as TEXT, so ordering happens in memory, not in SQL.
        var rows = await db.PayrollRecords.ToListAsync(ct);
        return rows.OrderBy(r => r.PeriodStart).ToList();
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task AddPaymentAsync(PayrollTaxPayment payment, CancellationToken ct = default)
    {
        await db.Set<PayrollTaxPayment>().AddAsync(payment, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PayrollTaxPayment>> ListPaymentsAsync(CancellationToken ct = default)
    {
        var rows = await db.Set<PayrollTaxPayment>().ToListAsync(ct);
        return rows.OrderBy(p => p.PayDate).ToList();
    }
}
