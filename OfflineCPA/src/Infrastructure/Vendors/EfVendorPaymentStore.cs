using Application.Vendors;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Vendors;

/// <summary>EF store over <see cref="OfflineCPADbContext.VendorPayments"/>. One entry pays at most one vendor (unique LedgerEntryId).</summary>
public sealed class EfVendorPaymentStore(OfflineCPADbContext db) : IVendorPaymentStore
{
    public Task<VendorPayment?> FindByEntryAsync(Guid entryId, CancellationToken ct = default)
        => db.VendorPayments.FirstOrDefaultAsync(p => p.LedgerEntryId == entryId, ct);

    public async Task<IReadOnlyList<VendorPayment>> ListByVendorAsync(Guid vendorId, CancellationToken ct = default)
        => await db.VendorPayments.Where(p => p.VendorId == vendorId).OrderBy(p => p.LinkedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<VendorPayment>> ListAllAsync(CancellationToken ct = default)
        => await db.VendorPayments.OrderBy(p => p.LinkedAtUtc).ToListAsync(ct);

    public async Task AddAsync(VendorPayment payment, CancellationToken ct = default)
        => await db.VendorPayments.AddAsync(payment, ct);

    public Task RemoveAsync(VendorPayment payment, CancellationToken ct = default)
    {
        db.VendorPayments.Remove(payment);
        return Task.CompletedTask;
    }

    public Task SaveAsync(CancellationToken ct = default)
        => db.SaveChangesAsync(ct);
}
