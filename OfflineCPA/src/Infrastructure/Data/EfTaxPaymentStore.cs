using Application.Interfaces;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

/// <summary>EF Core store for estimated tax payments (TD-038).</summary>
public sealed class EfTaxPaymentStore(OfflineCPADbContext db) : ITaxPaymentStore
{
    public async Task<IReadOnlyList<TaxPayment>> ListAsync(int taxYear, CancellationToken ct = default)
        => await db.TaxPayments.Where(p => p.TaxYear == taxYear).ToListAsync(ct);

    public Task<TaxPayment?> FindAsync(Guid id, CancellationToken ct = default)
        => db.TaxPayments.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task AddAsync(TaxPayment payment, CancellationToken ct = default)
        => await db.TaxPayments.AddAsync(payment, ct);

    public void Remove(TaxPayment payment)
        => db.TaxPayments.Remove(payment);

    public Task SaveChangesAsync(CancellationToken ct = default)
        => db.SaveChangesAsync(ct);
}
